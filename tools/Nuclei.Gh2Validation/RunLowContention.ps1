[CmdletBinding()]
param(
    [ValidateRange(15, 600)][int]$TimeoutSeconds = 60,
    [ValidateSet('low-contention')][string]$Fixture = 'low-contention',
    [ValidateRange(3, 30)][int]$Repeats = 3,
    [switch]$PreviewSample,
    [switch]$Preview3D,
    [switch]$Benchmark,
    [string]$Gh1Source,
    [string]$Gh2Source,
    [string]$RhinoExe = 'C:\Program Files\Rhino 9\System\Rhino.exe',
    [string]$PythonExe = 'python'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PreviewSample -or $Preview3D -or $Benchmark) { throw 'This diagnostic does not run preview or benchmarks.' }
if ($Preview3D -and -not $PreviewSample) { throw 'Preview3D requires PreviewSample.' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\run-' + [guid]::NewGuid().ToString('N'))
$gh1 = Join-Path $run 'gh1'
$gh2 = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
if (-not $Gh1Source) { $Gh1Source = Join-Path $repo 'src\v4\Nuclei4\bin\Release\net7.0-windows' }
if (-not $Gh2Source) { $Gh2Source = Join-Path $repo 'development\gh2-validation\scratch\test-host\GH2-parity-20261201' }
Get-ChildItem -LiteralPath $gh1Source -File | Where-Object {
    $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)'
} |
    Copy-Item -Destination (Join-Path $gh1 'Libraries')
Get-ChildItem -LiteralPath $gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' |
    Copy-Item -Destination $gh2
$gh1Gha = Join-Path $gh1 'Libraries\Nuclei4.gha'
$shared = Join-Path $gh2 'Nuclei4.dll'
if ((Get-FileHash $gh1Gha).Hash -ne (Get-FileHash $shared).Hash) { throw 'Staged shared GH1/GH2 binaries differ.' }
$hashes = @(Get-ChildItem -File (Join-Path $gh1 'Libraries'), $gh2 | Get-FileHash -Algorithm SHA256 |
    ForEach-Object { @{ path = $_.Path; sha256 = $_.Hash } })
$env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
$env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $run 'gh1-identity.log'
$env:NUCLEI_GH1_RESULT = Join-Path $run 'gh1-fixture.log'
$env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $run 'gh2-identity.log'
$env:NUCLEI_GH2_RESULT = Join-Path $run 'gh2-fixture.log'
$env:NUCLEI_PARITY_RUN_ROOT = $run
$env:NUCLEI_PARITY_FIXTURE = $Fixture
$env:NUCLEI_PARITY_REPEATS = [string]$Repeats
$env:NUCLEI_PREVIEW_3D = if ($Preview3D) { '1' } else { '0' }
$env:NUCLEI_PARITY_BENCHMARK = if ($Benchmark) { '1' } else { '0' }
$env:NUCLEI_LIFECYCLE_RUN_ROOT = $run
$env:NUCLEI_GH2_LIFECYCLE_RESULT = Join-Path $run 'gh2-lifecycle-for-preview.log'

function Invoke-Host([string]$macro, [string]$scheme) {
    $args = @('/scheme=' + $scheme, '/notemplate', '/netcore', ('/runscript="' + $macro + '"'))
    $process = Start-Process -FilePath $RhinoExe -ArgumentList $args -WindowStyle Hidden -PassThru
    $finished = $process.WaitForExit($TimeoutSeconds * 1000)
    $process.Refresh()
    if (-not $finished) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        return @{ status = 'blocked'; reason = 'Rhino host timed out'; pid = $process.Id }
    }
    return @{ status = if ($process.ExitCode -eq 0) { 'completed' } else { 'blocked' }; exitCode = $process.ExitCode; pid = $process.Id }
}
function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
$gh1Macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + (ScriptCommand 'gh1_low_contention_probe.py')
$gh2Macro = '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'gh2_low_contention_probe.py')
if ($PreviewSample) {
    $gh1Macro += (ScriptCommand 'gh1_preview_sample.py')
    $gh2Macro += (ScriptCommand 'gh2_lifecycle_probe.py') + (ScriptCommand 'gh2_preview_sample.py')
}
$gh1Macro += '_-Exit _Enter'
$gh2Macro += '_-Exit _Enter'
$previewArg = if ($PreviewSample) { ' -PreviewSample' } else { '' }
if ($Preview3D) { $previewArg += ' -Preview3D' }
if ($Benchmark) { $previewArg += ' -Benchmark' }
$summary = @{ status = 'blocked'; gh1 = $null; gh2 = $null; hashes = $hashes; run = $run;
    fixture = $Fixture; repeats = $Repeats; replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Fixture $Fixture -Repeats $Repeats -TimeoutSeconds $TimeoutSeconds -PythonExe `"$PythonExe`" -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`"$previewArg" }
try {
    $summary.gh1 = Invoke-Host $gh1Macro 'NucleiGh1Probe'
    if ($summary.gh1.status -eq 'completed' -and (Test-Path $env:NUCLEI_GH1_RESULT) -and
        (Select-String -Quiet -SimpleMatch 'GH1_TINY_CAPTURES=PASS' $env:NUCLEI_GH1_RESULT)) {
        $summary.gh1.status = 'captured'
    } else {
        if ($summary.gh1.status -ne 'blocked') { $summary.gh1.reason = 'GH1 identity or fixture capture incomplete' }
        $summary.gh1.status = 'blocked'
    }

    # GH2 reads this shared discovery file only during startup. Always restore
    # its exact bytes after the bounded process, including on failure.
    $include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
    $before = [IO.File]::ReadAllBytes($include)
    try {
        [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
        $summary.gh2 = Invoke-Host $gh2Macro 'NucleiGH2Verification'
    } finally {
        [IO.File]::WriteAllBytes($include, $before)
        if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { throw 'GH2 discovery restoration failed.' }
    }
    if ($summary.gh2.status -eq 'completed' -and (Test-Path $env:NUCLEI_GH2_RESULT) -and
        (Select-String -Quiet -SimpleMatch 'GH2_TINY_CAPTURES=PASS' $env:NUCLEI_GH2_RESULT)) {
        $summary.gh2.status = 'captured'
    } else {
        if ($summary.gh2.status -ne 'blocked') { $summary.gh2.reason = 'GH2 identity or fixture capture incomplete' }
        $summary.gh2.status = 'blocked'
    }
    if ($summary.gh1.status -eq 'captured' -and $summary.gh2.status -eq 'captured') {
        $comparisonText = & $PythonExe (Join-Path $PSScriptRoot 'compare_low_contention.py') $run $Fixture $Repeats | Out-String
        $comparisonPath = Join-Path $run 'comparison.json'
        [IO.File]::WriteAllText($comparisonPath, $comparisonText)
        $comparison = $comparisonText | ConvertFrom-Json
        $summary.status = if ($comparison.status -eq 'pass') { 'diagnostic_pass' } else { $comparison.status }
        $summary.comparison = $comparisonPath
        $summary.firstUnrun = 'starter parity and remaining gates are not covered by this diagnostic'
        if ($comparison.status -eq 'blocked') { $summary.firstUnrun = $comparison.reason }
        if ($comparison.status -eq 'mismatch') { $summary.firstFailure = $comparison.reason }
        if ($Fixture -eq 'starter') {
            $variationText = & $PythonExe (Join-Path $PSScriptRoot 'variation.py') $run --repeats $Repeats | Out-String
            $variationPath = Join-Path $run 'variation.json'
            [IO.File]::WriteAllText($variationPath, $variationText)
            $summary.variation = $variationPath
        }
        if ($Benchmark) {
            $benchmarkText = & $PythonExe (Join-Path $PSScriptRoot 'compare_benchmark.py') $run | Out-String
            $benchmarkPath = Join-Path $run 'benchmark-comparison.json'
            [IO.File]::WriteAllText($benchmarkPath, $benchmarkText)
            $summary.benchmark = ($benchmarkText | ConvertFrom-Json).status
            $summary.benchmarkComparison = $benchmarkPath
        }
        if ($PreviewSample) {
            $gh1Preview = Join-Path $run 'gh1-preview.log'
            $gh2Preview = Join-Path $run 'preview-sample.log'
            $summary.previewCapture = if ((Test-Path $gh1Preview) -and (Test-Path $gh2Preview) -and
                (Select-String -Quiet -SimpleMatch 'GH1_PREVIEW_CAPTURE=PASS' $gh1Preview) -and
                (Select-String -Quiet -SimpleMatch 'GH2_PREVIEW_CAPTURE=PASS' $gh2Preview)) { 'captured_unverified' } else { 'blocked' }
            if ($summary.previewCapture -eq 'captured_unverified') {
                $previewText = & $PythonExe (Join-Path $PSScriptRoot 'compare_preview.py') $run | Out-String
                $previewPath = Join-Path $run 'preview-comparison.json'
                [IO.File]::WriteAllText($previewPath, $previewText)
                $summary.previewCapture = ($previewText | ConvertFrom-Json).status
                $summary.previewComparison = $previewPath
            }
        }
    } else {
        $summary.firstUnrun = if ($summary.gh1.status -ne 'captured') { 'GH1 component registry and captures' } else { 'GH2 identity and captures' }
    }
} catch { $summary.error = $_.Exception.ToString() }
finally {
    $temp = Join-Path $run 'summary.json.tmp'
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $temp -Encoding UTF8
    Move-Item -LiteralPath $temp -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'diagnostic_pass') { exit 2 }
