$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $fw 'WPF'
$refs=@("/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/r:$wpf\UIAutomationClient.dll","/r:$wpf\UIAutomationTypes.dll","/r:$fw\System.Xaml.dll","/r:$fw\System.Drawing.dll","/r:$fw\System.Windows.Forms.dll","/r:$fw\System.Web.Extensions.dll")
$work=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('codextray-diag-'+[guid]::NewGuid().ToString('N'))))
$exe=Join-Path $work.FullName 'diagnostics-checks.exe'
try {
 $source=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
 & (Join-Path $fw 'csc.exe') /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /define:DIAGNOSTIC_TESTS /main:CodexTray.DiagnosticExportChecks "/out:$exe" @refs @source (Join-Path $PSScriptRoot 'DiagnosticExportChecks.cs')
 if($LASTEXITCODE -ne 0){throw 'Diagnostic test compile failed.'}
 & $exe $work.FullName
 if($LASTEXITCODE -ne 0){throw 'Diagnostic checks failed.'}
} finally {
 foreach($name in @('diagnostics-checks.exe','dispatch-timing.log','dispatch-diagnostics-v1.log','safe.txt','cap.txt','untrusted.txt','unsupported.zip')){
  $path=Join-Path $work.FullName $name
  if([IO.File]::Exists($path)){[IO.File]::Delete($path)}
 }
 if($work.Exists -and @(Get-ChildItem -LiteralPath $work.FullName -Force).Count -eq 0){$work.Delete($false)}
}
