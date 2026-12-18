param([string]$OutputPath)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrEmpty($OutputPath)) { $OutputPath = Join-Path $PSScriptRoot '电量坞.exe' }
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) {
    $compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compilerPath)) {
    throw '.NET Framework C# compiler was not found.'
}
$frameworkPath = Split-Path -Parent $compilerPath
$metadataPath = Join-Path $env:WINDIR 'System32\WinMetadata'
$compilerArguments = @(
    '/nologo', '/codepage:65001', '/target:winexe', '/platform:anycpu', '/optimize+', '/langversion:5',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll',
    '/reference:System.Web.Extensions.dll', '/reference:System.IO.Compression.dll',
    '/reference:Microsoft.CSharp.dll',
    ('/reference:' + (Join-Path $frameworkPath 'System.Runtime.dll')),
    ('/reference:' + (Join-Path $frameworkPath 'System.Runtime.WindowsRuntime.dll')),
    ('/reference:' + (Join-Path $frameworkPath 'System.Runtime.InteropServices.WindowsRuntime.dll')),
    ('/reference:' + (Join-Path $metadataPath 'Windows.Foundation.winmd')),
    ('/reference:' + (Join-Path $metadataPath 'Windows.Devices.winmd')),
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'source\app.manifest')),
    ('/out:' + $OutputPath),
    (Join-Path $PSScriptRoot 'source\Program.cs'),
    (Join-Path $PSScriptRoot 'source\GitHubUpdates.cs'),
    (Join-Path $PSScriptRoot 'source\UpdateInstaller.cs'),
    (Join-Path $PSScriptRoot 'source\UpdateWindow.cs'),
    (Join-Path $PSScriptRoot 'source\BatteryReader.cs'),
    (Join-Path $PSScriptRoot 'source\Monitor.cs'),
    (Join-Path $PSScriptRoot 'source\DeviceConnectionWatcher.cs'),
    (Join-Path $PSScriptRoot 'source\AssemblyInfo.cs'),
    (Join-Path $PSScriptRoot 'source\StartupManager.cs'),
    (Join-Path $PSScriptRoot 'source\Appearance.cs'),
    (Join-Path $PSScriptRoot 'source\DesktopWidget.cs'),
    (Join-Path $PSScriptRoot 'source\WidgetSettings.cs')
)
$appIconPath = Join-Path $PSScriptRoot 'source\app.ico'
if (Test-Path -LiteralPath $appIconPath) { $compilerArguments += ('/win32icon:' + $appIconPath) }
& $compilerPath @compilerArguments
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
Write-Output $OutputPath
