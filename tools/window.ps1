# Works the trainer window from a script, for tests.
#   .\window.ps1 -start
#   .\window.ps1 -flip "Unlimited health;Instant scan" -shot window.png
#   .\window.ps1 -flip all        flips all 19
#   .\window.ps1 -close
param([string]$flip = "", [string]$shot = "", [switch]$start, [switch]$close)
$title = "Subnautica 2 trainer (Steam version)"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;public class Win{[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint f);}'
[Win]::SetProcessDPIAware() | Out-Null
if ($start) {
    Start-Process "$PSScriptRoot\..\$title.exe"
    for ($i = 0; $i -lt 20; $i++) { Start-Sleep -m 500; $p = Get-Process $title -EA SilentlyContinue; if ($p -and $p.MainWindowHandle -ne 0) { break } }
}
$p = Get-Process $title -EA SilentlyContinue
if (-not $p) { "The trainer is not running"; exit }
$A = [Windows.Automation.AutomationElement]
$root = $A::FromHandle($p.MainWindowHandle)
if ($flip) {
    $isButton = New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)
    $names = $flip -split ';'
    foreach ($e in $root.FindAll('Descendants', $isButton)) {
        $n = $e.Current.Name; $t = $null
        if (-not $e.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern, [ref]$t)) { continue }
        if (($flip -eq 'all' -and $n -ne 'Hotkeys') -or $names -contains $n) { $t.Toggle(); Start-Sleep -m 250; "$n -> $($t.Current.ToggleState)" }
    }
}
if ($shot) {
    Start-Sleep -m 500; $b = $root.Current.BoundingRectangle
    $i = New-Object Drawing.Bitmap ([int]$b.Width), ([int]$b.Height); $g = [Drawing.Graphics]::FromImage($i); $dc = $g.GetHdc()
    [Win]::PrintWindow($p.MainWindowHandle, $dc, 2) | Out-Null; $g.ReleaseHdc($dc)
    $i.Save($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($shot)); "Saved $shot"
}
if ($close) { $p.CloseMainWindow() | Out-Null; "Closed: " + $p.WaitForExit(12000) }
