[CmdletBinding()]
param([ValidateRange(15, 600)][int]$TimeoutSeconds = 90, [switch]$PreviewSample, [switch]$Preview3D, [switch]$Fallback, [string]$Gh2Source)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\lifecycle-' + [guid]::NewGuid().ToString('N'))
$stage = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path $stage | Out-Null
if (-not $Gh2Source) { $Gh2Source = Join-Path $repo 'development\gh2-validation\scratch\test-host\GH2-parity-20261201' }
$source = $Gh2Source
Get-ChildItem -LiteralPath $source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $stage
$env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $run 'identity.log'
$env:NUCLEI_GH2_LIFECYCLE_RESULT = Join-Path $run 'lifecycle.log'
$env:NUCLEI_LIFECYCLE_RUN_ROOT = $run
$env:NUCLEI_PREVIEW_3D = if ($Preview3D) { '1' } else { '0' }
$env:NUCLEI_VOLUME_FALLBACK = if ($Fallback) { '1' } else { '0' }
if ($Fallback -and -not $PreviewSample) { throw 'Fallback requires PreviewSample.' }
$include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
$before = [IO.File]::ReadAllBytes($include)
$previewArg = if ($PreviewSample) { ' -PreviewSample' } else { '' }
if ($Preview3D) { $previewArg += ' -Preview3D' }
if ($Fallback) { $previewArg += ' -Fallback' }
$summary = @{ status = 'blocked'; run = $run; firstUnrun = 'bounded GH2 lifecycle checks';
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TimeoutSeconds $TimeoutSeconds -Gh2Source `"$Gh2Source`"$previewArg";
    hashes = @(Get-ChildItem -LiteralPath $stage -File | Get-FileHash -Algorithm SHA256 | ForEach-Object { @{ path = $_.Path; sha256 = $_.Hash } }) }
try {
    [IO.File]::WriteAllText($include, (Join-Path $stage 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
    $macro = '_GH2 -_RunPythonScript ' + (Join-Path $PSScriptRoot 'gh2_lifecycle_probe.py') + ' _Enter '
    if ($PreviewSample) { $macro += '-_RunPythonScript ' + (Join-Path $PSScriptRoot 'gh2_preview_sample.py') + ' _Enter ' }
    $macro += '-_RunPythonScript ' + (Join-Path $PSScriptRoot 'gh2_identity.py') + ' _Enter -_RunPythonScript ' + (Join-Path $PSScriptRoot 'gh2_run_trace.py') + ' _Enter'
    $process = Start-Process -FilePath 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiGH2Verification','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
    $summary.pid = $process.Id
    $tracePath = Join-Path $run 'run-trace.log'
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline -and -not $process.HasExited -and -not (Test-Path -LiteralPath $tracePath)) {
        Start-Sleep -Milliseconds 250
        $process.Refresh()
    }
    $traceComplete = Test-Path -LiteralPath $tracePath
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
    if (-not $traceComplete) {
        $summary.reason = 'Rhino host exited or timed out before the idle trace completed'
    } else {
        if (-not (Test-Path $env:NUCLEI_GH2_IDENTITY_RESULT) -or -not (Test-Path $env:NUCLEI_GH2_LIFECYCLE_RESULT)) { $summary.reason = 'Missing host evidence' }
        else {
            $identity = Get-Content -Raw -LiteralPath $env:NUCLEI_GH2_IDENTITY_RESULT
            foreach ($pair in @(@('Nuclei4.GH2','Nuclei4.GH2.rhp'), @('Nuclei4','Nuclei4.dll'), @('Nuclei4.Gpu.D3D11','Nuclei4.Gpu.D3D11.dll'))) {
                $expected = 'ASSEMBLY=' + $pair[0] + ' LOCATION=' + (Join-Path $stage $pair[1]) + ' MVID='
                if (-not $identity.Contains($expected)) { throw "Loaded identity mismatch: $($pair[0])" }
            }
            if (Select-String -Quiet -SimpleMatch 'GH2_LIFECYCLE_BOUNDED=PASS' $env:NUCLEI_GH2_LIFECYCLE_RESULT) {
                $summary.bounded = 'pass'
                if ($PreviewSample) {
                    $previewLog = Join-Path $run 'preview-sample.log'
                    $summary.previewSample = if ((Test-Path $previewLog) -and (Select-String -Quiet -SimpleMatch 'GH2_PREVIEW_CAPTURE=PASS' $previewLog)) { 'captured_unverified' } else { 'blocked' }
                    if ($Fallback) { $summary.fallback = if ((Test-Path $previewLog) -and (Select-String -Quiet -SimpleMatch 'GH2_VOLUME_FALLBACK=PASS' $previewLog)) { 'pass_sample' } else { 'blocked' } }
                }
                if (Select-String -Quiet -SimpleMatch 'GH2_RUN_TRACE=PASS' $tracePath) {
                    $summary.status = 'pass'; $summary.firstUnrun = 'onscreen viewport and speed gate; broader lifecycle acceptance'
                } else { $summary.reason = 'Continuous Run or viewport trace incomplete; see run-trace.log' }
            } else { $summary.status = 'fail'; $summary.reason = 'See lifecycle.log for first failed assertion' }
        }
    }
} catch { $summary.reason = $_.Exception.ToString() }
finally {
    [IO.File]::WriteAllBytes($include, $before)
    if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { throw 'GH2 discovery restoration failed.' }
    $temp = Join-Path $run 'summary.json.tmp'
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $temp -Encoding UTF8
    Move-Item -LiteralPath $temp -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'pass') { exit 2 }
