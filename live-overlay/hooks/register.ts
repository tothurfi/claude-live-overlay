import type { EngineInterface, Register } from 'claude-code'

type Status = 'pending' | 'in_progress' | 'completed'
type Task = { id: string; text: string; status: Status }
type Entry = { id: string; kind: 'text' | 'tool' | 'user'; text: string; mark: 'run' | 'ok' | 'fail'
  at?: number; end?: number; tool?: string; detail?: string; error?: string; phase?: string
}
type Dollar = EngineInterface

const HEARTBEAT_MS = 5000
const INBOX_MS = 1000
const FEED_SIZE = 160

const short = (text: string, max = 70) => {
  const line = text.replace(/\s+/g, ' ').trim()

  return line.length > max ? `${line.slice(0, max - 1)}…` : line
}

// The reply's markdown marks mean nothing in a plain window.
const plain = (text: string) => text.replace(/[*`#]+/g, '')

const base = (path: string) => path.split(/[\\/]/).filter(Boolean).pop() ?? path

const describe = (e: Record<string, unknown>) => {
  const tool = String(e.tool)
  const arg = (key: string) => (typeof e[key] === 'string' ? (e[key] as string) : '')

  const name = tool.split('__').pop() ?? tool
  const label: Record<string, string> = {
    execute_luau: 'Luau-szkript futtatása', get_console_output: 'Konzol ellenőrzése',
    start_stop_play: 'Játékteszt kezelése', read_file: 'Fájl olvasása',
    write_file: 'Fájl írása', edit_file: 'Fájl szerkesztése', bash: 'Terminálparancs',
    grep: 'Keresés a projektben', glob: 'Fájlok keresése',
  }
  if (Object.prototype.hasOwnProperty.call(label, name)) return label[name]!
  switch (tool) {
    case 'Bash':
    case 'PowerShell':
      return `Parancs: ${arg('description') || arg('command')}`
    case 'Read':
      return `Olvas: ${base(arg('file_path'))}`
    case 'Edit':
      return `Szerkeszt: ${base(arg('file_path'))}`
    case 'Write':
      return `Fájlt ír: ${base(arg('file_path'))}`
    case 'Grep':
    case 'Glob':
      return `Keres: ${arg('pattern')}`
    case 'WebFetch':
      return `Weboldalt olvas: ${arg('url')}`
    case 'WebSearch':
      return `Keres a weben: ${arg('query')}`
    case 'Agent':
      return `Alügynök: ${arg('description')}`
    case 'Skill':
      return `Skill: ${arg('skill')}`
    case 'AskUserQuestion':
      return 'Kérdez tőled, válaszra vár'
    default:
      return `Eszköz: ${tool}`
  }
}

const detailOf = (args: Record<string, unknown>) =>
  [args.file_path, args.path, args.command, args.pattern].find((x): x is string => typeof x === 'string')?.slice(0, 1500)

type Session = {
  dir: string | undefined
  file: string | undefined
  title: string
  isHidden: boolean
  state: 'working' | 'done' | 'idle'
  step: string
  tasks: Task[]
  feed: Entry[]
  tokens: { input: number; output: number }
  // The figures are those of the current request alone.
  turn: { startedAt?: number; endedAt?: number; usdBefore?: number }
  isReading: boolean
  queue: Promise<void>
  turnId?: string
  measured?: boolean
  model?: string
  read?: number
  created?: number
  calls: number
  failed: number
  ended?: boolean
  receipts: { name: string; ok: boolean; reason?: string }[]
  active: Map<string, Entry>
}

// Writes run one after another, so an older state never lands on a newer one.
function save($: Dollar, s: Session) {
  s.queue = s.queue.then(async () => {
    if (!s.dir || s.isHidden || s.ended) return
    const { title, state, step, tasks, feed, tokens } = s
    const usage = await $.session.usage().catch(() => undefined)
    const cost = usage?.cost
    const { startedAt, endedAt, usdBefore } = s.turn
    const usd =
      cost?.usd === undefined || usdBefore === undefined ? undefined : cost.usd - usdBefore
    const stats =
      startedAt === undefined ? undefined : { startedAt, endedAt, ...(s.measured ? tokens : {}), usd, usdBefore,
        read: s.read, created: s.created, model: s.model, calls: s.calls, failed: s.failed }

    s.file = `${s.dir}\\session-${await $.session.id()}.json`
    await $.fs.write(
      s.file,
      JSON.stringify({ title, state, step, tasks, feed, stats, chatEnabled: true, protocol: 2, turnId: s.turnId, receipts: s.receipts,
        since: usage?.startedAt, cost: cost?.usd, context: usage?.context?.percent, limits: usage?.rateLimits, active: [...s.active.values()] }),
    )
  }).catch(error => {
    $.ui.log(`live-overlay: ${String(error)}`, { to: 'debug' })
  })

  return s.queue
}

// A new row goes to the end; one already listed changes where it stands.
function put(s: Session, entry: Entry) {
  const old = s.feed.find(one => one.id === entry.id)
  entry.at ??= old?.at
  s.feed = s.feed.some(one => one.id === entry.id)
    ? s.feed.map(one => (one.id === entry.id ? entry : one))
    : [...s.feed, entry].slice(-FEED_SIZE)
  let length = 0
  for (let i = s.feed.length - 1; i >= 0; i--) {
    length += s.feed[i]!.text.length
    if (length > 180000) { s.feed = s.feed.slice(i + 1); break }
  }
}

// Takes what was typed in the window and enters it into this session's chat.
async function readInbox($: Dollar, s: Session) {
  if (!s.dir || s.isHidden || s.isReading) return
  s.isReading = true

  try {
    const sessionId = await $.session.id()
    const prefix = `msg-${sessionId}-`
    const stop = `stop-${sessionId}-`
    const names = (await $.fs.list(s.dir))
      .filter(entry => entry.kind === 'file' && !entry.isLink).map(entry => entry.name)
      .filter(name => (name.startsWith(prefix) || name.startsWith(stop)) &&
        /^(?:[0-9]+|[a-f0-9]{32})\.txt$/.test(name.slice(name.startsWith(stop) ? stop.length : prefix.length)))
      .sort()

    for (const name of names) {
      const path = `${s.dir}\\${name}`
      const text = String(await $.fs.read(path)).trim()

      if (s.ended || sessionId !== await $.session.id()) break
      await $.fs.remove(path)
      const receipt = async (ok: boolean, reason?: string) => {
        s.receipts = [...s.receipts, { name, ok, reason: reason && short(reason, 240) }].slice(-20)
        await save($, s)
      }
      if (name.startsWith(stop)) {
        if (!text || text !== s.turnId || s.state !== 'working') await receipt(false, 'A kör már nem aktív.')
        else await $.turn.abort({ turnId: text }).then(() => receipt(true), err => receipt(false, String(err)))
      } else if (text) {
        const midTurn = s.state === 'working'
        void $.prompt.submit({ text, asUser: true, wait: false }).then(async result => {
          if (result.drop !== undefined) return receipt(false, result.drop)
          if (midTurn) put(s, { id: name, kind: 'user', text: text.slice(0, 32000), at: await $.clock.now(), mark: 'ok' })
          await receipt(true)
        }).catch(error => receipt(false, String(error)))
      }
    }
  } catch (error) {
    $.ui.log(`live-overlay: ${String(error)}`, { to: 'debug' })
  } finally {
    s.isReading = false
  }
}

// A checklist written into the reply (`- [ ]`, `- [x]`) counts where no task
// tool keeps one: some sessions have none.
function readChecklist(s: Session, answer: string) {
  if (s.tasks.some(task => !task.id.startsWith('md-'))) return
  const rows = [...answer.matchAll(/^\s*[-*] \[([ xX])\] +(.+)$/gm)]

  if (rows.length > 0) {
    s.tasks = rows.map((row, index) => ({
      id: `md-${index}`,
      text: short(plain(row[2] ?? '')),
      status: row[1] === ' ' ? 'pending' : 'completed',
    }))
  }
}

async function launch($: Dollar, s: Session, show = false) {
  if (!s.dir || s.isHidden) return false
  const quote = (text: string) => text.replaceAll("'", "''")
  const script = `${$.plugin.root}\\overlay\\overlay.ps1`
  const args = `-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "${script}" -Dir "${s.dir}"${show ? ' -Show' : ''}`
  // Start-Process detaches the window; a second copy exits by itself.
  const ran = await $.process.run([
    'powershell.exe',
    '-NoProfile',
    '-NonInteractive',
    '-Command',
    `Start-Process -FilePath powershell.exe -WindowStyle Hidden -ArgumentList '${quote(args)}'`,
  ])

  return ran.exitCode === 0
}

export const register: Register = on => {
  const s: Session = {
    dir: undefined,
    file: undefined,
    title: '',
    isHidden: false,
    state: 'idle',
    step: 'Várakozik',
    tasks: [],
    feed: [],
    tokens: { input: 0, output: 0 },
    turn: {},
    isReading: false,
    queue: Promise.resolve(), calls: 0, failed: 0, receipts: [], active: new Map(),
  }

  let sequence = 0
  on('session.start', async ($, e, next) => {
    const started = await next(e)
    const local = await $.env.get('LOCALAPPDATA')

    await $.command.register({
      name: 'overlay',
      description: 'A mini státuszablak újranyitása',
    })

    // Windows only, and not for the memory plugin's own background sessions.
    s.dir = local ? `${local}\\live-overlay` : undefined
    s.ended = false
    s.title = base(e.cwd)
    s.isHidden = e.cwd.includes('.claude-mem')

    if (s.dir && !s.isHidden) {
      try {
        const id = await $.session.id()
        const old = JSON.parse(String(await $.fs.read(`${s.dir}\\session-${id}.json`)))

        if (Array.isArray(old.tasks)) s.tasks = old.tasks
        if (Array.isArray(old.feed)) s.feed = old.feed.slice(-FEED_SIZE).filter((row: Entry) => row.mark !== 'run')
        if (Array.isArray(old.receipts)) s.receipts = old.receipts.slice(-20)
        if (old.protocol === 2 && old.stats?.endedAt) {
          s.measured = old.stats.input !== undefined
          s.read = old.stats.read
          s.created = old.stats.created
          s.model = old.stats.model
          s.calls = old.stats.calls
          s.failed = old.stats.failed
          const { input, output, startedAt, endedAt, usdBefore } = old.stats

          s.tokens = { input: input ?? 0, output: output ?? 0 }
          s.turn = { startedAt, endedAt, usdBefore }
        }
      } catch {
        // No earlier state for this session.
      }

      await save($, s)
      await launch($, s)
      $.clock.every(HEARTBEAT_MS, () => save($, s))
      $.clock.every(INBOX_MS, () => readInbox($, s))
    }

    return started
  })

  on('command.run', { command: 'overlay' }, async $ => {
    await save($, s)

    return {
      text: (await launch($, s, true))
        ? 'Overlay ablak elindítva.'
        : 'Az overlay ablakot nem sikerült elindítani (csak Windowson működik).',
    }
  })

  on('turn.start', async ($, e, next) => {
    if (e.agentId === undefined) {
      s.state = 'working'
      s.step = 'Gondolkodik…'
      s.turnId = e.turnId
      s.measured = false
      s.calls = s.failed = 0
      s.read = s.created = s.model = undefined
      s.tokens = { input: 0, output: 0 }
      s.turn = {
        startedAt: await $.clock.now(),
        usdBefore: (await $.session.usage()).cost?.usd,
      }
      if (e.text.trim() !== '') {
        put(s, { id: e.turnId, kind: 'user', text: e.text.slice(0, 32000), at: s.turn.startedAt, mark: 'ok' })
      }
      // A finished list, or one from the last reply's text, makes way for the next.
      if (s.tasks.every(task => task.status === 'completed' || task.id.startsWith('md-'))) {
        s.tasks = []
      }
      await save($, s)
    }

    return next(e)
  })

  on('turn.complete', async ($, e, next) => {
    if (e.agentId === undefined) {
      s.state = 'done'
      s.turnId = undefined
      s.active.clear()
      s.turn = { ...s.turn, endedAt: await $.clock.now() }
      s.step =
        e.reason === 'answer' ? 'Kész' : e.reason === 'aborted' ? 'Megszakítva' : 'Hiba történt'
      await save($, s)
    }

    return next(e)
  })

  // What Claude writes between its tool calls, as the terminal shows it. It is
  // taken as it streams, so it lands ahead of the tool row that follows it.
  on('turn.step', async function* ($, e, next) {
    const stream = next(e)
    const id = `${e.turnId}-${e.index}`
    const at = await $.clock.now()
    let lastFlush = at
    let answer = ''
    let shown = 0
    let item = await stream.next()

    while (!item.done) {
      const chunk = item.value

      if (e.agentId === undefined) {
        if (chunk.kind === 'text') answer += chunk.text
        // Saved every few dozen characters, and before anything that follows.
        const isDue = chunk.kind === 'text' ? answer.length - shown >= 40 : answer.length > shown

        if (isDue && answer.trim() !== '') {
          const now = await $.clock.now()
          if (now - lastFlush >= 220) {
          lastFlush = now
          shown = answer.length
          put(s, { id, kind: 'text', at, text: answer.slice(0, 64000) + (answer.length > 64000 ? '\n[… csonkolva]' : ''), mark: 'ok' })
          readChecklist(s, answer)
          await save($, s)
          }
        }
      }

      yield chunk
      item = await stream.next()
    }

    if (e.agentId === undefined && answer.trim() !== '') {
      put(s, { id, kind: 'text', at, text: answer.slice(0, 64000) + (answer.length > 64000 ? '\n[… csonkolva]' : ''), mark: 'ok' })
      readChecklist(s, answer)
      await save($, s)
    }

    const { usage } = item.value

    // Subagents' requests count too: their tokens are spent all the same.
    if (usage) {
      s.measured = true
      if (e.agentId === undefined) s.model = usage.model ?? e.model
      if (usage.cache_read_input_tokens != null) s.read = (s.read ?? 0) + usage.cache_read_input_tokens
      if (usage.cache_creation_input_tokens != null) s.created = (s.created ?? 0) + usage.cache_creation_input_tokens
      s.tokens.input += usage.input_tokens
      s.tokens.output += usage.output_tokens
      await save($, s)
    }

    return item.value
  })

  // Observe only. The original host always decides permission requests.
  on('classic.PermissionRequest', async ($, e, next) => {
    const matches = [...s.active.values()].filter(x => x.tool === e.tool_name && x.phase === 'check')
    // Calls of one tool may run side by side: the one asking is told by its target.
    const detail = detailOf((e.tool_input ?? {}) as Record<string, unknown>)
    const asking = matches.find(x => x.detail === detail) ?? matches[0]
    if (asking) {
      asking.phase = e.tool_name === 'AskUserQuestion' ? 'input' : 'permission'
      await save($, s)
    }
    return next(e)
  })

  on('tool.run', async ($, e, next) => {
    const row = s.active.get(String(e.tool_use_id))
    if (row) {
      row.phase = e.tool === 'AskUserQuestion' ? 'input' : 'running'
      await save($, s)
    }
    return next(e)
  })

  on('tool.call', async ($, e, next) => {
    const key = String(e.tool_use_id ?? ('local-' + ++sequence))

    s.state = 'working'
    const text = short(describe(e as unknown as Record<string, unknown>))
    let mark: Entry['mark'] = 'fail'

    const args = e as unknown as Record<string, unknown>
    const row: Entry = { id: key, kind: 'tool', text, tool: e.tool, phase: 'check', mark: 'run',
      at: await $.clock.now(), detail: detailOf(args) }
    s.calls++
    s.active.set(key, row)
    put(s, row)
    s.step = 'Dolgozik…'
    await save($, s)

    try {
      const ran = await next(e)

      if (ran.deny === undefined && !ran.isError) mark = 'ok'
      else row.error = short(String(ran.deny ?? (typeof ran.result === 'string' ? ran.result : 'Az eszköz hibát jelzett.')), 500)

      if (ran.deny === undefined && !ran.isError) {
        if (e.tool === 'TodoWrite') {
          s.tasks = e.todos.map((todo, index) => ({
            id: `todo-${index}`,
            text: short(todo.content),
            status: todo.status,
          }))
        } else if (e.tool === 'TaskCreate') {
          const made = (ran.result as { task?: { id: string } } | undefined)?.task

          if (made) {
            s.tasks = [
              ...s.tasks.filter(task => task.id !== made.id),
              { id: made.id, text: short(e.subject), status: 'pending' },
            ]
          }
        } else if (e.tool === 'TaskUpdate') {
          const { taskId, status, subject } = e

          s.tasks =
            status === 'deleted'
              ? s.tasks.filter(task => task.id !== taskId)
              : s.tasks.map(task =>
                  task.id === taskId
                    ? {
                        id: task.id,
                        text: subject ? short(subject) : task.text,
                        status: status ?? task.status,
                      }
                    : task,
                )
        }
      }

      return ran
    } finally {
      row.end = await $.clock.now()
      row.mark = mark
      if (mark === 'fail') s.failed++
      s.active.delete(key)
      if (s.state === 'working') s.step = s.active.size ? 'Dolgozik…' : 'Gondolkodik…'
      await save($, s)
    }
  })

  on('session.end', async ($, e, next) => {
    s.ended = true
    await s.queue
    if (s.file) {
      try {
        await $.fs.remove(s.file)
      } catch {
        // Already gone.
      }
      s.file = undefined
    }
    // After /clear the process goes on under a new session id.
    s.tasks = []
    s.feed = []
    s.tokens = { input: 0, output: 0 }
    s.turn = {}
    s.receipts = []
    s.active.clear()
    s.turnId = undefined
    s.ended = false
    s.state = 'idle'
    s.step = 'Várakozik'

    return next(e)
  })
}
