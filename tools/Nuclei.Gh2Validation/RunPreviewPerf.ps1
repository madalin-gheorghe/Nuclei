[CmdletBinding()]
param(
    [ValidateRange(60,1800)][int]$TimeoutSeconds = 600,
    [ValidateRange(16,2048)][int]$Size = 512,
    [ValidateRange(2,1000000)][int]$Particles = 262144,
    [ValidateRange(8,200)][int]$Warmups = 20,
    [ValidateRange(7,50)][int]$Batches = 7,
    [ValidateRange(2,64)][int]$StepsPerBatch = 32,
    [string]$Gh1Source,
    [string]$Gh2Source,
    [string]$RhinoExe = 'C:\Program Files\Rhino 9\System\Rhino.exe'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not $Gh1Source) { $Gh1Source = Join-Path $repo 'development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows' }
if (-not $Gh2Source) { $Gh2Source = Join-Path $repo 'development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows' }
$run = Join-Path $repo ('development\gh2-validation\scratch\preview-perf-' + [guid]::NewGuid().ToString('N'))
$gh1 = Join-Path $run 'gh1'
$gh2 = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
$summary = @{ status = 'blocked'; solverStatus = 'unrun'; run = $run; cases = @();
    scope = 'three fresh serial counterbalanced pairs, particle-preview-on, viewport redraw CPU submission and solver GPU timeline';
    firstUnrun = 'matched runtime fingerprints, solver benchmark and viewport timing';
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Size $Size -Particles $Particles -Warmups $Warmups -Batches $Batches -StepsPerBatch $StepsPerBatch -TimeoutSeconds $TimeoutSeconds -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`" -RhinoExe `"$RhinoExe`"" }
try {
    Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object {
        $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)'
    } | Copy-Item -Destination (Join-Path $gh1 'Libraries')
    Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
    if ((Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.gha')).Hash -ne (Get-FileHash (Join-Path $gh2 'Nuclei4.dll')).Hash) { throw 'Staged shared GH1/GH2 binaries differ.' }
    $summary.hashes = @(Get-ChildItem -File (Join-Path $gh1 'Libraries'), $gh2 | Get-FileHash -Algorithm SHA256 | ForEach-Object { @{ path = $_.Path; sha256 = $_.Hash } })
    $env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
    $env:NUCLEI_PERF_SIZE = [string]$Size
    $env:NUCLEI_PERF_PARTICLES = [string]$Particles
    $env:NUCLEI_PERF_WARMUPS = [string]$Warmups
    $env:NUCLEI_PERF_BATCHES = [string]$Batches
    $env:NUCLEI_PERF_STEPS = [string]$StepsPerBatch
    function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
    $pairOrders = @(@('gh1','gh2'), @('gh2','gh1'), @('gh1','gh2'))
    for ($i = 0; $i -lt $pairOrders.Count; $i++) {
        $pairDir = Join-Path $run ('pair-' + ($i + 1))
        New-Item -ItemType Directory -Force -Path $pairDir | Out-Null
        foreach ($hostName in $pairOrders[$i]) {
            $env:NUCLEI_PERF_HOST = $hostName
            $env:NUCLEI_PERF_RUN_ROOT = $pairDir
            $env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $pairDir 'gh1-identity.log'
            $env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $pairDir 'gh2-identity.log'
            if ($hostName -eq 'gh1') {
                $macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + (ScriptCommand 'perf_viewport_probe.py') + '_-Exit _Enter'
                $scheme = 'NucleiGh1Probe'
            } else {
                $macro = '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'perf_viewport_probe.py') + '_-Exit _Enter'
                $scheme = 'NucleiGH2Verification'
            }
            $include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
            $before = $null
            try {
                if ($hostName -eq 'gh2') {
                    $before = [IO.File]::ReadAllBytes($include)
                    [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
                }
                $arguments = @('/scheme=' + $scheme, '/notemplate', '/netcore', ('/runscript="' + $macro + '"'))
                $process = Start-Process -FilePath $RhinoExe -ArgumentList $arguments -WindowStyle Hidden -PassThru
                if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
                    Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
                    throw "$hostName pair $($i + 1) timed out; stopped only PID $($process.Id)"
                }
                $process.Refresh()
                if ($process.ExitCode -ne 0) { throw "$hostName pair $($i + 1) Rhino exit code $($process.ExitCode)" }
            } finally {
                if ($null -ne $before) {
                    [IO.File]::WriteAllBytes($include, $before)
                    if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { throw 'GH2 discovery restoration failed.' }
                }
            }
            $casePath = Join-Path $pairDir ($hostName + '-preview-perf.json')
            if (-not (Test-Path -LiteralPath $casePath)) { throw "$hostName pair $($i + 1) wrote no result" }
            $case = [IO.File]::ReadAllText($casePath) | ConvertFrom-Json
            $summary.cases += @{ pair = $i + 1; host = $hostName; path = $casePath; status = $case.status; pid = $process.Id }
            if ($case.status -ne 'captured') { throw "$hostName pair $($i + 1) blocked: $($case.reason)" }
        }
    }
    $summary.firstUnrun = 'validate fingerprints and timing comparisons with ComparePreviewPerf.py; viewport timing remains unrun'
    $summary.status = 'captured_unverified'
} catch { $summary.error = $_.Exception.ToString() }
finally {
    $path = Join-Path $run 'summary.json'
    [IO.File]::WriteAllText($path + '.tmp', ($summary | ConvertTo-Json -Depth 10))
    Move-Item -LiteralPath ($path + '.tmp') -Destination $path
    Write-Output "Summary: $path"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'captured_unverified') { exit 2 }
