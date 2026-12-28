# Builds "Subnautica 2 trainer (Steam version).exe" with the C# compiler that ships with Windows.
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $s = "$PSScriptRoot\src"
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 64,64; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
$g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(10,59,80))),1,1,62,62)
$g.DrawArc((New-Object Drawing.Pen ([Drawing.Color]::FromArgb(125,230,228)),8),12,12,40,40,-90,270); $g.FillEllipse([Drawing.Brushes]::OrangeRed,25,25,14,14); $g.Dispose()
$m = New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png); $p = $m.ToArray()
$w = New-Object IO.BinaryWriter ([IO.File]::Create("$s\app.ico")); $w.Write([byte[]](0,0,1,0,1,0,64,64,0,0,1,0,32,0)); $w.Write([int]$p.Length); $w.Write([int]22); $w.Write($p); $w.Close()
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/out:$PSScriptRoot\Subnautica 2 trainer (Steam version).exe" "/win32icon:$s\app.ico" "/win32manifest:$s\app.manifest" "/resource:$s\Window.xaml,Window.xaml" "/resource:$s\background.jpg,background.jpg" "/lib:$fx\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll "/r:$fx\System.Xaml.dll" /r:System.Core.dll "$s\Memory.cs" "$s\Link.cs" "$s\Engine.cs" "$s\Program.cs"
if ($LASTEXITCODE -eq 0) { "Built" }
