$ErrorActionPreference = 'Stop'
$winDir = $env:WINDIR
if ([string]::IsNullOrWhiteSpace($winDir)) { throw 'Windows is required to build this Windows Forms application.' }
$compilers = @(
    (Join-Path $winDir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $winDir 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$compiler = $compilers | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Microsoft .NET Framework C# compiler (csc.exe) not found. Install the .NET Framework developer tooling.' }
$sourceFiles = @(
    'FileSorter.cs','Features.cs','Recycle.cs','SorterWindow.cs','FeatureTests.cs',
    'ImageViewer.cs','ResponsiveWindow.cs','Updater.cs','OperationHistory.cs',
    'CleanupTools.cs','CleanupUI.cs'
) | ForEach-Object { Join-Path $PSScriptRoot $_ }
foreach ($file in $sourceFiles) { if (-not (Test-Path -LiteralPath $file)) { throw "Missing source: $file" } }
$exe = Join-Path $PSScriptRoot 'FileSorter.exe'
if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
$compilerArgs = @('/nologo','/target:winexe','/optimize+','/codepage:65001',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')),
    '/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll',
    '/reference:System.Runtime.Serialization.dll', ('/out:' + $exe)) + $sourceFiles
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) { throw 'C# build failed; no EXE was produced.' }
$version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion
if ($version -ne '2.8.0.0') { throw "Built EXE has unexpected version $version (expected 2.8.0.0)." }
Write-Host "Built: $exe (v$version)"
