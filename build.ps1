$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$assets = Join-Path $root 'assets'
$dist = Join-Path $root 'dist'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null
New-Item -ItemType Directory -Force -Path $assets | Out-Null

$csFiles = @(
    (Join-Path $src 'AssemblyInfo.cs'),
    (Join-Path $src 'Loc.cs'),
    (Join-Path $src 'Config.cs'),
    (Join-Path $src 'Interop.cs'),
    (Join-Path $src 'CodexMonitor.cs'),
    (Join-Path $src 'DaemonPackage.cs'),
    (Join-Path $src 'DispatchTiming.cs'),
    (Join-Path $src 'DiagnosticExport.cs'),
    (Join-Path $src 'ChatUsage.cs'),
    (Join-Path $src 'DraftTransport.cs'),
    (Join-Path $src 'CodexPet.cs'),
    (Join-Path $src 'Theme.cs'),
    (Join-Path $src 'WidgetWindow.cs'),
    (Join-Path $src 'PopupWindow.cs'),
    (Join-Path $src 'SelfSetup.cs'),
    (Join-Path $src 'Program.cs')
)

$refs = @(
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$wpf\UIAutomationClient.dll",
    "/r:$wpf\UIAutomationTypes.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Web.Extensions.dll"
)

$exePath = Join-Path $dist 'CodexTray.exe'
$icoPath = Join-Path $assets 'app.ico'

Write-Output 'Building initial CodexTray.exe...'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$exePath" @refs @csFiles
if ($LASTEXITCODE -ne 0) { throw "csc failed (pass 1) with exit code $LASTEXITCODE" }

Write-Output 'Generating app.ico...'
$p = Start-Process -FilePath $exePath -ArgumentList @('--gen-icon', $icoPath) -Wait -PassThru -NoNewWindow
if ($p.ExitCode -ne 0 -or -not (Test-Path $icoPath)) {
    throw "Icon generation failed"
}

Write-Output 'Building final CodexTray.exe with icon...'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32icon:$icoPath" "/out:$exePath" @refs @csFiles
if ($LASTEXITCODE -ne 0) { throw "csc failed (pass 2) with exit code $LASTEXITCODE" }

$sizeKb = [math]::Round((Get-Item $exePath).Length / 1KB, 1)
Write-Output "Build succeeded: $exePath ($sizeKb KB)"
