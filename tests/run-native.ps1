# Exercise real native popup geometry using only invisible synthetic fixture windows.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$refs = @("/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/r:$wpf\UIAutomationClient.dll","/r:$wpf\UIAutomationTypes.dll","/r:$fw\System.Xaml.dll","/r:$fw\System.Drawing.dll","/r:$fw\System.Windows.Forms.dll","/r:$fw\System.Web.Extensions.dll")
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('codextray-native-' + [guid]::NewGuid().ToString('N'))))
$exe = Join-Path $work.FullName 'native-checks.exe'
try {
    $source = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
    & $csc /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /main:CodexTray.NativeReview "/out:$exe" @refs @source (Join-Path $PSScriptRoot 'NativeAnchorChecks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Native test build failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Native window checks failed.' }
} finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
    if ($work.Exists -and @(Get-ChildItem -LiteralPath $work.FullName -Force).Count -eq 0) { $work.Delete($false) }
}
