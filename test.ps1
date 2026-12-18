$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$tests = Join-Path $PSScriptRoot 'artifacts\MonitorTests.exe'
[IO.Directory]::CreateDirectory((Split-Path -Parent $tests)) | Out-Null
$files = 'source\BatteryReader.cs', 'source\Monitor.cs', 'source\WidgetSettings.cs', 'source\GitHubUpdates.cs', 'tests\UpdateTests.cs', 'tests\MonitorTests.cs' |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
& $compiler /nologo /codepage:65001 /langversion:5 /target:exe /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll ('/out:' + $tests) @files
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
& $tests
if ($LASTEXITCODE -ne 0) { throw 'Monitor tests failed.' }
