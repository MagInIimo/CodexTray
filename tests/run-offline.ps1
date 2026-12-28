# Compile the production sources and run an alternate, offline main in a temporary directory.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$refs = @("/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/r:$wpf\UIAutomationClient.dll","/r:$wpf\UIAutomationTypes.dll","/r:$fw\System.Xaml.dll","/r:$fw\System.Drawing.dll","/r:$fw\System.Windows.Forms.dll","/r:$fw\System.Web.Extensions.dll")
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('codextray-offline-' + [guid]::NewGuid().ToString('N'))))
$exe = Join-Path $work.FullName 'offline-checks.exe'
try {
    $source = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
    & $csc /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /main:CodexTray.OfflineChecks "/out:$exe" @refs @source (Join-Path $PSScriptRoot 'OfflineChecks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Offline test build failed.' }
    & $exe $work.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Offline checks failed.' }
} finally {
    # Delete only individual artifacts owned by this invocation, never recurse.
    foreach ($name in @('offline-checks.exe','fixture-rollout.jsonl','meta-fixture.jsonl','config.json','config.json.bak','config.json.tmp','migration.json','pet-fixture.json','pet-fixture.sqlite','pet-fixture.sqlite-wal','pet-fixture.sqlite-shm','pet-fixture.sqlite-journal','pet-assets-fixture.asar','config.toml','.codex-global-state.json','budget-stop-fixture.json','budget-stop-fixture.json.bak','budget-stop-fixture.json.tmp','draft-reservation-fixture.json','draft-reservation-fixture.json.bak','draft-reservation-fixture.json.tmp','draft-rollout-fixture.jsonl')) {
        $path = Join-Path $work.FullName $name
        if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
    if ($work.Exists -and @(Get-ChildItem -LiteralPath $work.FullName -Force).Count -eq 0) { $work.Delete($false) }
}
