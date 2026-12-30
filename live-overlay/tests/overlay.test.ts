import { expect, mock, test } from 'claude-code/testing'

test('a tool call and its checklist reach the state file', async ($, on) => {
  const written: string[] = []
  const launched: string[][] = []

  const clock = mock.clock(on)
  const sent: string[] = []
  const inbox = new Map([['msg-abc-1.txt', 'szia']])

  on('session.usage', () => ({
    value: { startedAt: 0, context: { window: 200000, percent: 12 }, rateLimits: [{ kind: 'five_hour', percentUsed: 23.5 }] },
  }))
  on('fs.list', () => ({
    value: [...inbox.keys()].map(name => ({ name, kind: 'file' as const, size: 4, mtimeMs: 0, isLink: false })),
  }))
  on('fs.remove', () => {
    inbox.clear()

    return { value: undefined }
  })
  on('prompt.submit', (_, e) => {
    sent.push(e.text)

    return { text: e.text }
  })
  on('env.get', () => ({ value: 'C:\\Local' }))
  on('session.id', () => ({ value: 'abc' }))
  on('command.register', () => ({ value: { command: 'overlay' } }))
  on('fs.read', (_, e) => {
    if (e.path.endsWith('msg-abc-1.txt')) return { value: 'szia' }
    throw new Error('missing')
  })
  on('fs.write', (_, e) => {
    written.push(e.text)

    return { value: undefined }
  })
  on('process.run', (_, e) => {
    launched.push([...e.argv])

    return {
      value: {
        exitCode: 0,
        stdout: '',
        stderr: '',
        isStdoutTruncated: false,
        isStderrTruncated: false,
      },
    }
  })
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('tool.call', (_, e) => ({
    result: e.tool === 'TaskCreate' ? { task: { id: '1', subject: 'Első' } } : {},
  }))

  on('turn.step', async function* (_: unknown, e: { turnId: string; index: number }) {
    yield { kind: 'text', index: 0, text: e.index === 0 ? 'Most **megnézem** a fájlt.' : '- [x] kész\n- [ ] hátravan' } as never

    return {
      turnId: e.turnId,
      index: e.index,
      answer: e.index === 0 ? 'Most **megnézem** a fájlt.' : '- [x] kész\n- [ ] hátravan',
      toolUses: [],
      stopReason: 'end_turn',
      usage: { input_tokens: 100, output_tokens: 7, model: 'm' },
    } as never
  } as never)

  on('turn.start', (_, e) => ({ turnId: e.turnId }))

  await $.session.start({ cwd: 'C:\\work\\demo', surface: 'terminal', isInteractive: true })
  await $.turn.start({ text: 'első kérés', turnId: 't' })
  await $.tool.call({ tool: 'TaskCreate', subject: 'Első', description: 'd' })
  await $.tool.call({ tool: 'TaskUpdate', taskId: '1', status: 'completed' })

  const step = $.turn.step({ turnId: 't', index: 0, model: 'm', messageCount: 1 })

  while (!(await step.next()).done);

  await clock.advance(1000)

  const last = JSON.parse(written[written.length - 1] ?? '{}')

  await $.turn.start({ text: 'új kérdés', turnId: 'u' })
  const second = $.turn.step({ turnId: 'u', index: 1, model: 'm', messageCount: 1 })

  while (!(await second.next()).done);

  expect(JSON.parse(written[written.length - 1] ?? '{}').tasks).toEqual([
    { id: 'md-0', text: 'kész', status: 'completed' },
    { id: 'md-1', text: 'hátravan', status: 'pending' },
  ])
  expect(launched.length).toBe(1)
  expect(sent).toEqual(['szia'])
  expect(last.stats).toEqual({ startedAt: 0, input: 100, output: 7, model: 'm', calls: 2, failed: 0 })
  expect(last.limits).toEqual([{ kind: 'five_hour', percentUsed: 23.5 }])
  expect(last.chatEnabled).toBe(true)
  expect(last.title).toBe('demo')
  expect(last.tasks).toEqual([{ id: '1', text: 'Első', status: 'completed' }])
  expect(last.feed.map((one: { text: string; mark: string }) => `${one.text} ${one.mark}`)).toEqual([
    'első kérés ok',
    'Eszköz: TaskCreate ok',
    'Eszköz: TaskUpdate ok',
    'Most **megnézem** a fájlt. ok',
    // Sent from the window mid-turn: listed at once, as no turn starts for it.
    'szia ok',
  ])
})

test('a permission request marks the call that asks, and a stop reaches only its own turn', async ($, on) => {
  const states: { active: { detail?: string; phase: string }[]; receipts: { name: string; ok: boolean }[] }[] = []
  const aborted: string[] = []
  const clock = mock.clock(on)
  const stale = `stop-abc-${'a'.repeat(32)}.txt`
  const good = `stop-abc-${'b'.repeat(32)}.txt`
  const inbox = new Map<string, string>()

  on('session.usage', () => ({ value: { startedAt: 0, context: { window: 200000, percent: 12 }, rateLimits: [] } }))
  on('fs.list', () => ({
    value: [...inbox.keys()].map(name => ({ name, kind: 'file' as const, size: 4, mtimeMs: 0, isLink: false })),
  }))
  on('fs.remove', (_, e) => {
    inbox.delete(e.path.split('\\').pop() ?? '')

    return { value: undefined }
  })
  on('env.get', () => ({ value: 'C:\\Local' }))
  on('session.id', () => ({ value: 'abc' }))
  on('command.register', () => ({ value: { command: 'overlay' } }))
  on('fs.read', (_, e) => {
    const text = inbox.get(e.path.split('\\').pop() ?? '')
    if (text === undefined) throw new Error('missing')

    return { value: text }
  })
  on('fs.write', (_, e) => {
    states.push(JSON.parse(e.text))

    return { value: undefined }
  })
  on('process.run', () => ({
    value: { exitCode: 0, stdout: '', stderr: '', isStdoutTruncated: false, isStderrTruncated: false },
  }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('turn.start', (_, e) => ({ turnId: e.turnId }))
  on('turn.abort', (_, e) => {
    aborted.push(e.turnId)

    return { value: undefined }
  })
  on('classic.PermissionRequest', () => ({}))

  const release: (() => void)[] = []
  // Held where the engine asks: after `tool.call`, before `tool.run`.
  on('tool.check', async () => {
    await new Promise<void>(done => release.push(done))

    return { decision: 'allow' as const }
  })
  on('tool.call', () => ({ result: {} }))

  await $.session.start({ cwd: 'C:\\work\\demo', surface: 'terminal', isInteractive: true })
  await $.turn.start({ text: 'kérés', turnId: 't' })
  const calls = ['one', 'two'].map(command => $.tool.call({ tool: 'Bash', command }))
  for (let i = 0; i < 2000 && release.length < 2; i++) await Promise.resolve()

  await $.classic.PermissionRequest({
    hook_event_name: 'PermissionRequest', session_id: 'abc', transcript_path: '', cwd: '',
    tool_name: 'Bash', tool_input: { command: 'two' },
  })
  expect(states[states.length - 1]!.active.map(x => `${x.detail} ${x.phase}`)).toEqual(['one check', 'two permission'])

  inbox.set(stale, 'old').set(good, 't')
  await clock.advance(1000)
  expect(aborted).toEqual(['t'])
  expect(states[states.length - 1]!.receipts.map(x => x.ok)).toEqual([false, true])

  release.forEach(done => done())
  await Promise.all(calls)
  expect(states[states.length - 1]!.active).toEqual([])
})
