param([string]$OutDir = $PSScriptRoot)
# Builds Grip.exe with the C# compiler that ships with Windows (.NET Framework 4.x). No SDK needed.
# Run make-icon.ps1 first if you change the icon.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
$src = Join-Path $PSScriptRoot "src"
$out = Join-Path $OutDir "Grip.exe"
$ico = Join-Path $src "app.ico"
& $csc /nologo /nowarn:0108 /target:winexe /optimize+ /out:$out `
    /win32icon:$ico "/resource:$ico,app.ico" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
    "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" `
    (Join-Path $src "Program.cs") (Join-Path $src "UI.cs") `
    (Join-Path $src "DualSense.cs") (Join-Path $src "Pad.cs") (Join-Path $src "VirtualPad.cs") (Join-Path $src "Feel.cs") (Join-Path $src "Sound.cs") (Join-Path $src "Remap.cs") (Join-Path $src "ButtonsPage.cs") (Join-Path $src "PadKeyboard.cs") (Join-Path $src "Mic.cs") (Join-Path $src "PadMouse.cs") (Join-Path $src "OldName.cs") (Join-Path $src "AssemblyInfo.cs") (Join-Path $src "PadUI.cs")
if ($LASTEXITCODE -eq 0) { Write-Host "Built $out" }
$opus = Join-Path $PSScriptRoot "lib\libopus-0.dll" # speaker sound encoder (BSD licence, see lib\Opus.txt)
$to = Join-Path $OutDir "libopus-0.dll"
if ((Test-Path $opus) -and -not (Test-Path $to)) { Copy-Item $opus $to }
exit $LASTEXITCODE
