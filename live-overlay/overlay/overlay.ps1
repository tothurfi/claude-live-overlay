param(
 [Parameter(Mandatory=$true)][string]$Dir,
 [int]$ExitAfterSeconds=0,
 [string]$Snapshot,
 [int]$PreviewMode=2,
 [string]$PreviewPage,
 [switch]$Show
)
$ErrorActionPreference='Stop'
$preview = [bool]$Snapshot
$created = $false
$name = if ($preview) { "Local\live-overlay-preview-$PID" } else { 'Local\live-overlay' }
$mutex = New-Object System.Threading.Mutex($true,$name,[ref]$created)
$wake = New-Object System.Threading.EventWaitHandle($false,'AutoReset',"$name-wake")
if (-not $created) {
    # Already running: /overlay brings a hidden or click-through window back.
    if ($Show) { [void]$wake.Set() }
    $wake.Dispose(); $mutex.Dispose(); return
}
try {
    Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Windows.Forms,System.Drawing,System.Web.Extensions
    $refs = 'System.dll','System.Core.dll','System.Xaml.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Web.Extensions.dll','System.Xml.dll',[Windows.Window].Assembly.Location,[Windows.Media.Brush].Assembly.Location,[Windows.Point].Assembly.Location
    $files = 'State.cs','Window.cs','Layout.cs','Timeline.cs','Panels.cs' | ForEach-Object {Join-Path $PSScriptRoot $_}
    Add-Type -Path $files -ReferencedAssemblies $refs -IgnoreWarnings -WarningAction SilentlyContinue
    $window = New-Object Levi.Desk($Dir,$preview)
    $window.Resources = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Theme.xaml')))
    if (-not $preview) { $window.Wake = $wake; $window.Source = $PSScriptRoot }
    if ($preview) {
        $window.PreviewData($PreviewMode,$PreviewPage)
        $window.Add_ContentRendered({
            $window.UpdateLayout()
            $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap([int]$window.ActualWidth,[int]$window.ActualHeight,96,96,[Windows.Media.PixelFormats]::Pbgra32)
            $bitmap.Render($window)
            $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
            $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
            $stream = [IO.File]::Create($Snapshot)
            try {$encoder.Save($stream)} finally {$stream.Close()}
            $window.Close()
        })
    }
    if ($ExitAfterSeconds -gt 0) {
        $quit = New-Object Windows.Threading.DispatcherTimer
        $quit.Interval = [TimeSpan]::FromSeconds($ExitAfterSeconds)
        $quit.Add_Tick({ $quit.Stop(); $window.Close() })
        $quit.Start()
    }
    # Not ShowDialog: hiding a dialog window ends it.
    $app = New-Object Windows.Application
    $app.Add_DispatcherUnhandledException({
        try { [IO.File]::WriteAllText((Join-Path $Dir 'overlay-error.log'),"$(Get-Date -Format s) $($_.Exception)") } catch {}
        $_.Handled = $true
    })
    [void]$app.Run($window)
} finally {
    $mutex.ReleaseMutex()
    $mutex.Dispose()
    $wake.Dispose()
}
if ($window.Outdated) {
    Start-Process -FilePath powershell.exe -WindowStyle Hidden -ArgumentList "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`" -Dir `"$Dir`""
}
