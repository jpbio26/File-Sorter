param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$exe = Join-Path $projectRoot 'FileSorter.exe'
$reports = Join-Path $projectRoot 'qa-results'
New-Item -ItemType Directory -Force -Path $reports | Out-Null
if (-not $SkipBuild) { & (Join-Path $projectRoot 'build.ps1'); if ($LASTEXITCODE -ne 0) { throw 'Windows build failed.' } }
if (-not (Test-Path -LiteralPath $exe)) { throw "Missing compiled executable: $exe" }
$version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion
if ($version -ne '2.8.0.0') { throw "Wrong built EXE version: $version" }
$checks = @(
    [PSCustomObject]@{ Flag = '--self-test'; Report = 'engine-test.txt' },
    [PSCustomObject]@{ Flag = '--feature-test'; Report = 'feature-test.txt' }
)
foreach ($check in $checks) {
    $target = Join-Path $reports $check.Report
    if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force }
    $process = Start-Process -FilePath $exe -ArgumentList @($check.Flag, ('"' + $target + '"')) -Wait -PassThru
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $target)) {
        $details = if (Test-Path -LiteralPath $target) { Get-Content -LiteralPath $target -Raw } else { '(report missing)' }
        throw "QA failed: $($check.Flag). Exit=$($process.ExitCode). $details"
    }
    $result = Get-Content -LiteralPath $target -Raw
    if (-not $result.StartsWith('PASS:')) { throw "QA failed: $($check.Flag): $result" }
    Write-Host "$($check.Flag): $result"
}
Write-Host 'Automated Windows QA passed. Manual GUI / Recycle Bin / updater installation checks are still required.'
