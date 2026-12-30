# Drives the real window in a throwaway folder: powershell -STA -ExecutionPolicy Bypass -File tests\window.test.ps1
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..\overlay'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Windows.Forms,System.Drawing,System.Web.Extensions
$refs = 'System.dll','System.Core.dll','System.Xaml.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Web.Extensions.dll','System.Xml.dll',[Windows.Window].Assembly.Location,[Windows.Media.Brush].Assembly.Location,[Windows.Point].Assembly.Location
Add-Type -Path ('State.cs','Window.cs','Layout.cs','Timeline.cs','Panels.cs' | ForEach-Object { Join-Path $src $_ }) -ReferencedAssemblies $refs -IgnoreWarnings -WarningAction SilentlyContinue
$flags = [Reflection.BindingFlags]'Instance,Static,NonPublic,Public'
$script:failed = 0
function Check([string]$Name, $Ok) { if ($Ok) { "ok    $Name" } else { $script:failed++; "FAIL  $Name" } }
function Field($o, [string]$n) { ,$o.GetType().GetField($n, $flags).GetValue($o) }
function Call($o, [string]$n) { [void]$o.GetType().GetMethod($n, $flags).Invoke($o, [object[]]$args) }
function Pump([int]$Ms) {
    $frame = New-Object Windows.Threading.DispatcherFrame
    $t = New-Object Windows.Threading.DispatcherTimer; $t.Interval = [TimeSpan]::FromMilliseconds($Ms)
    $t.Add_Tick({ $t.Stop(); $frame.Continue = $false }.GetNewClosure()); $t.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Write-Session([string]$Id, [hashtable]$More = @{}) {
    $d = @{ title = "Projekt $Id"; state = 'working'; step = 'Gondolkodik…'; tasks = @(); feed = @(); active = @(); receipts = @(); chatEnabled = $true; protocol = 2; turnId = 't' }
    foreach ($k in $More.Keys) { $d[$k] = $More[$k] }
    $f = Join-Path $dir "session-$Id.json"
    [IO.File]::WriteAllText("$f.new", (ConvertTo-Json $d -Depth 6 -Compress)); Move-Item "$f.new" $f -Force
}
function Open-Desk {
    $w = New-Object Levi.Desk($dir, $false)
    $w.Resources = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $src 'Theme.xaml')))
    $w.Show(); Pump 900; $w
}
$dir = Join-Path ([IO.Path]::GetTempPath()) "live-overlay-test-$PID"
[void](New-Item -ItemType Directory $dir)
try {
    # No hotkeys, so the test takes none from a running overlay; one muted event, which once lost every setting.
    [IO.File]::WriteAllText("$dir\preferences.json", '{"mode":2,"font":14,"keys":["None","None","None","None","None","None","None"],"muted":["Kész"],"names":{},"boxes":{}}')
    [IO.File]::WriteAllText("$dir\session-broken.json", '{"title":')
    $usage = @{ cost = 1.5; context = 42; stats = @{ startedAt = 1; endedAt = 61001; input = 2500; output = 800 }; limits = @(
        @{ kind = 'five_hour'; percentUsed = 23.5; resetsAt = [DateTime]::UtcNow.AddHours(2).ToString('o') }
        @{ kind = 'seven_day'; percentUsed = 90; resetsAt = [DateTime]::UtcNow.AddHours(-1).ToString('o') }) }
    Write-Session 'a' $usage; Write-Session 'b'
    $w = Open-Desk
    $opt = Field $w 'opt'; $all = Field $w 'sessions'
    Check 'settings with a muted event are read back' ($opt.font -eq 14 -and $opt.muted -contains 'Kész')
    Check 'two sessions found, the broken file ignored' ($all.Count -eq 2)

    Call $w 'SelectSession' $all['a']; $line = Field $w 'miniTime'
    Check 'the bottom line shows time, tokens, cost and the plan window still running' ($line.Text -match '01:01' -and $line.Text -match '800' -and $line.Text -match '1\.50' -and $line.Text -match '24%' -and $line.Text -notmatch '90%|42%')
    $opt.hide.Add('Költség'); Call $w 'UpdateTime'
    Check 'an item switched off leaves the bottom line' ($line.Text -notmatch '1\.50' -and $line.Text -match '01:01')

    $area = [Windows.SystemParameters]::WorkArea
    $w.Width = 500; $w.Left = $area.Right - 500; $w.Top = $area.Bottom - $w.Height
    Call $w 'Mode' 0 $true; Pump 100
    Check 'collapsing at the right edge keeps the right corner' ([Math]::Abs($w.Left + $w.Width - $area.Right) -lt 1.5 -and [Math]::Abs($w.Top + $w.Height - $area.Bottom) -lt 1.5)
    Call $w 'Mode' 2 $true; Pump 100
    Check 'each view keeps its own size' ($w.Width -eq 500)
    $w.Left = $area.Left; $w.Top = $area.Top
    Call $w 'Mode' 0 $true; Call $w 'Mode' 3 $true; Call $w 'Mode' 0 $true; Call $w 'Mode' 2 $true; Pump 100
    Check 'views at the left edge do not drift' ($w.Left -eq $area.Left -and $w.Top -eq $area.Top)
    $w.Left = 90000; $w.Top = 90000; Call $w 'Fit' $false
    Check 'a window off the screen comes back' ($w.Left + $w.Width -le [Windows.SystemParameters]::VirtualScreenLeft + [Windows.SystemParameters]::VirtualScreenWidth + 1)

    $w.Hide(); Pump 200; $w.Show(); Pump 200
    Check 'hiding does not end the window' ($w.IsVisible)

    Call $w 'Pin'; Pump 100
    Check 'unpinned, it can be found on the taskbar' ($w.ShowInTaskbar -and -not $w.Topmost -and $w.IsVisible)
    $cover = New-Object Windows.Window -Property @{ Title = 'cover'; ShowActivated = $false; Left = $w.Left; Top = $w.Top; Width = 300; Height = 200 }
    $cover.Show(); Pump 100
    Add-Type -Namespace T -Name Z -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);'
    function Test-Above($a, $b) { $h = (New-Object Windows.Interop.WindowInteropHelper $b).Handle; $x = (New-Object Windows.Interop.WindowInteropHelper $a).Handle
        while (($h = [T.Z]::GetWindow($h, 3)) -ne [IntPtr]::Zero) { if ($h -eq $x) { return $true } }; $false }
    $covered = -not (Test-Above $w $cover)
    Call $w 'Raise'; Pump 100
    Check 'calling a covered window brings it to the front' ($covered -and (Test-Above $w $cover) -and -not $w.Topmost)
    $cover.Close(); Call $w 'Pin'; Pump 100
    Check 'pinned again, it leaves the taskbar' (-not $w.ShowInTaskbar -and $w.Topmost)

    $input = Field $w 'input'
    Call $w 'SelectSession' $all['a']; $input.Text = 'üzenet a-nak'
    Call $w 'SelectSession' $all['b']; Check 'drafts stay with their session' ($input.Text -eq '' -and $all['a'].draft -eq 'üzenet a-nak')
    Call $w 'SelectSession' $all['a']; Call $w 'Send' $false
    $sent = @(Get-ChildItem $dir -Filter 'msg-*.txt')
    Check 'a message goes to the chosen session only' ($sent.Count -eq 1 -and $sent[0].Name -match '^msg-a-[a-f0-9]{32}\.txt$' -and [IO.File]::ReadAllText($sent[0].FullName) -eq 'üzenet a-nak')
    Write-Session 'a' @{ receipts = @(@{ name = $sent[0].Name; ok = $false; reason = 'elutasítva' }) }; Pump 900
    Check 'a refused message returns to the editor' ($input.Text -eq 'üzenet a-nak' -and $all['a'].feedback -match 'elutasítva')
    $input.Text = ''

    $ask = @{ id = 'x'; kind = 'tool'; text = 'Parancs: törlés'; tool = 'Bash'; mark = 'run'; phase = 'permission' }
    Write-Session 'b' @{ active = @($ask); feed = @($ask) }; Pump 900
    Check 'a permission request elsewhere is shown, the view stays' ($all['b'].Status -eq 'Engedélyre vár' -and (Field $w 'current').id -eq 'a' -and (Field $w 'top').Children[0].Content.Text -match 'Engedélyre vár')

    $rows = 1..160 | ForEach-Object { @{ id = "r$_"; kind = 'tool'; text = "Olvas: fajl$_.ts"; tool = "T$_"; mark = 'ok'; at = 1 } }
    Write-Session 'a' @{ feed = $rows }; Pump 900
    $scroll = Field $w 'scroll'
    Check 'the list follows new events at the bottom' ($scroll.ScrollableHeight -gt 0 -and $scroll.VerticalOffset -ge $scroll.ScrollableHeight - 3)
    $scroll.ScrollToVerticalOffset(40); Pump 200
    $rows += @{ id = 'new'; kind = 'text'; text = 'Új üzenet'; mark = 'ok' }; Write-Session 'a' @{ feed = $rows }; Pump 900
    Check 'scrolled up, the list stays and offers a jump' ([Math]::Abs($scroll.VerticalOffset - 40) -lt 30 -and (Field $w 'jump').Visibility -eq 'Visible')
    $clock = [Diagnostics.Stopwatch]::StartNew()
    1..20 | ForEach-Object { $all['a'].data.feed[-1].text = 'x' * (100 * $_); Call $w 'Feed'; $w.UpdateLayout() }
    $each = $clock.ElapsedMilliseconds / 20
    Check "a streaming update on a full list is quick ($each ms)" ($each -lt 60)

    Remove-Item "$dir\session-a.json"; Pump 900
    Check 'an ended session is told from a lost one, and the view moves on' ($all['a'].Status -eq 'Befejeződött' -and (Field $w 'current').id -eq 'b')

    $me = [Diagnostics.Process]::GetCurrentProcess(); $before = $me.TotalProcessorTime.TotalMilliseconds; Pump 4000; $me.Refresh()
    $cpu = ($me.TotalProcessorTime.TotalMilliseconds - $before) / 40
    Check ("idle use of one core: {0:0.0}%, memory {1:0} MB" -f $cpu, ($me.WorkingSet64 / 1MB)) ($cpu -lt 5)

    $code = Join-Path $dir 'code'; [void](New-Item -ItemType Directory $code); [IO.File]::WriteAllText("$code\x.cs", '1'); (Get-Item "$code\x.cs").LastWriteTime = (Get-Date).AddMinutes(-5)
    $w.Source = $code; Pump 5500; (Get-Item "$code\x.cs").LastWriteTime = (Get-Date).AddMinutes(-1)
    1..14 | ForEach-Object { if (-not $w.Outdated) { Write-Session 'b' @{ step = "Dolgozik $_" }; Pump 500 } }
    Check 'an update is noticed while sessions are busy' $w.Outdated
    $w.Close(); Pump 100
    $w = Open-Desk; Check 'a restart keeps settings and size' ((Field $w 'opt').muted -contains 'Kész' -and (Field $w 'opt').font -eq 14 -and (Field $w 'opt').hide -contains 'Költség' -and $w.Width -eq 500); $w.Close()
} finally { Remove-Item $dir -Recurse -Force }
if ($script:failed) { "$script:failed failed"; exit 1 } else { 'all passed' }
