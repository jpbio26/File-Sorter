param([switch]$SkipBuild, [switch]$SkipQA)
$ErrorActionPreference = 'Stop'
$version = '2.8.0'
$exe = Join-Path $PSScriptRoot 'FileSorter.exe'
# Delete previously packaged outputs before validating a new build: never leave a stale EXE labeled as new.
$dist = Join-Path $PSScriptRoot 'dist'
if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'EXE build failed.' }
}
if (-not $SkipQA) {
    # qa-windows.ps1 throws on failure and does not set $LASTEXITCODE.
    & (Join-Path $PSScriptRoot 'qa-windows.ps1') -SkipBuild
}
if (-not (Test-Path -LiteralPath $exe)) { throw 'Cannot package: FileSorter.exe missing.' }
$builtVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion
if ($builtVersion -ne '2.8.0.0') { throw "Cannot package version $builtVersion as v$version" }
$dist = Join-Path $PSScriptRoot 'dist'
$staging = Join-Path $dist ('File-Sorter-FAC-v' + $version + '-Windows')
New-Item -ItemType Directory -Force -Path $dist | Out-Null
if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
New-Item -ItemType Directory -Force -Path $staging | Out-Null
Copy-Item -LiteralPath $exe -Destination (Join-Path $staging 'FileSorter.exe') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $staging 'README.md')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CHANGELOG.md') -Destination (Join-Path $staging 'CHANGELOG.md')
$sha = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText((Join-Path $staging 'FileSorter.exe.sha256'), $sha, (New-Object System.Text.UTF8Encoding($false)))
Copy-Item -LiteralPath $exe -Destination (Join-Path $dist 'FileSorter.exe') -Force
Copy-Item -LiteralPath (Join-Path $staging 'FileSorter.exe.sha256') -Destination (Join-Path $dist 'FileSorter.exe.sha256') -Force
$zip = Join-Path $dist ('File-Sorter-FAC-v' + $version + '-Windows.zip')
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -CompressionLevel Optimal
Write-Host "Windows EXE: $dist\FileSorter.exe"
Write-Host "Downloadable package: $zip"
Write-Host 'Keep personal files backed up; manual UI tests are still required before public distribution.'
