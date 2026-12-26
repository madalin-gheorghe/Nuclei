[CmdletBinding()]
param(
    [ValidateRange(60,600)][int]$TimeoutSeconds = 180,
    [string]$Gh1Source,
    [string]$Gh2Source,
    [string]$RhinoExe = 'C:\Program Files\Rhino 9\System\Rhino.exe'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not $Gh1Source) { $Gh1Source = Join-Path $repo 'development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows' }
if (-not $Gh2Source) { $Gh2Source = Join-Path $repo 'development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows' }
$run = Join-Path $repo ('development\gh2-validation\scratch\implicit-preview-' + [guid]::NewGuid().ToString('N'))
$gh1 = Join-Path $run 'gh1'; $gh2 = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
$summary = @{ status = 'blocked'; run = $run; scope = 'synthetic migrated implicit-reset preview and GPU-gate cancellation';
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TimeoutSeconds $TimeoutSeconds -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`" -RhinoExe `"$RhinoExe`"" }
$before = $null
try {
    Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object {
        $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)'
    } | Copy-Item -Destination (Join-Path $gh1 'Libraries')
    Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
    foreach ($pair in @(@('Nuclei4.gha','Nuclei4.dll'), @('Nuclei4.Gpu.D3D11.dll','Nuclei4.Gpu.D3D11.dll'))) {
        if ((Get-FileHash (Join-Path $gh1 ('Libraries\' + $pair[0]))).Hash -ne (Get-FileHash (Join-Path $gh2 $pair[1])).Hash) { throw 'Staged shared or GPU binaries differ.' }
    }
    $summary.hashes = @(Get-ChildItem -File (Join-Path $gh1 'Libraries'), $gh2 | Get-FileHash -Algorithm SHA256 | ForEach-Object { @{ path = $_.Path; sha256 = $_.Hash } })
    $env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
    $env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $run 'gh1-identity.log'
    $env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $run 'gh2-identity.log'
    $env:NUCLEI_IMPLICIT_PREVIEW_ROOT = $run
    $env:NUCLEI_IMPLICIT_CANCEL_HELPER_DIR = $PSScriptRoot
    $include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
    $before = [IO.File]::ReadAllBytes($include)
    [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
    function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
    $macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'implicit_preview_cancel_probe.py') + '_-Exit _Enter'
    $arguments = @('/scheme=NucleiGh2ImplicitPreviewProbe', '/notemplate', '/netcore', ('/runscript="' + $macro + '"'))
    $process = Start-Process -FilePath $RhinoExe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $summary.pid = $process.Id
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $progress = Join-Path $run 'progress.txt'
        if (Test-Path $progress) { $summary.lastStage = [IO.File]::ReadAllText($progress) }
        throw "Task-owned Rhino PID $($process.Id) timed out and was stopped."
    }
    $process.Refresh()
    if ($process.ExitCode -ne 0) { throw "Rhino exited with code $($process.ExitCode)." }
    $casePath = Join-Path $run 'implicit-cancel-preview.json'
    if (-not (Test-Path -LiteralPath $casePath)) { throw 'No diagnostic result written.' }
    $case = [IO.File]::ReadAllText($casePath) | ConvertFrom-Json
    if ($case.status -ne 'observed') { throw "Probe blocked: $($case.reason)" }
    $summary.result = $casePath
    $summary.status = 'captured_unverified'
    $summary.firstUnrun = 'compare preview frames, reset semantics and trail histories'
} catch { $summary.reason = $_.Exception.ToString() }
finally {
    if ($null -ne $before) {
        [IO.File]::WriteAllBytes($include, $before)
        if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { $summary.status = 'blocked'; $summary.reason = 'GH2 discovery restoration failed.' }
    }
    $path = Join-Path $run 'summary.json'
    [IO.File]::WriteAllText($path + '.tmp', ($summary | ConvertTo-Json -Depth 10))
    Move-Item -LiteralPath ($path + '.tmp') -Destination $path
    Write-Output "Summary: $path"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'captured_unverified') { exit 2 }
