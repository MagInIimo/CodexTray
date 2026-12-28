$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $fw 'WPF'
$refs=@("/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/r:$wpf\UIAutomationClient.dll","/r:$wpf\UIAutomationTypes.dll","/r:$fw\System.Xaml.dll","/r:$fw\System.Drawing.dll","/r:$fw\System.Windows.Forms.dll","/r:$fw\System.Web.Extensions.dll")
$work=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('codextray-latency-native-'+[guid]::NewGuid().ToString('N'))))
$exe=Join-Path $work.FullName 'latency-checks.exe'
try {
 $source=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
 & (Join-Path $fw 'csc.exe') /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /main:CodexTray.NativeLatencyChecks "/out:$exe" @refs @source (Join-Path $PSScriptRoot 'NativeLatencyChecks.cs')
 if($LASTEXITCODE -ne 0){throw 'Native latency test compile failed'}
 & $exe
 if($LASTEXITCODE -ne 0){throw 'Native latency test failed'}
}finally{
 if([IO.File]::Exists($exe)){[IO.File]::Delete($exe)}
 if($work.Exists -and @(Get-ChildItem -LiteralPath $work.FullName -Force).Count -eq 0){$work.Delete($false)}
}
