[CmdletBinding()]
param(
    [ValidateRange(30,300)][int]$TimeoutSeconds = 90,
    [string]$RhinoExe = 'C:\Program Files\Rhino 9\System\Rhino.exe'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\hidden-view-redraw-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $run | Out-Null
$env:NUCLEI_HIDDEN_VIEW_PROBE_ROOT = $run
$summary = @{ status = 'blocked'; run = $run; scope = 'hidden task-owned secondary viewport; redraw callback only, no capture or readback';
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TimeoutSeconds $TimeoutSeconds -RhinoExe `"$RhinoExe`"" }
try {
    $probe = Join-Path $PSScriptRoot 'hidden_view_redraw_probe.py'
    $macro = '-_RunPythonScript ' + $probe + ' _Enter _-Exit _Enter'
    $arguments = @('/scheme=NucleiHiddenViewRedrawProbe', '/notemplate', '/netcore', ('/runscript="' + $macro + '"'))
    $process = Start-Process -FilePath $RhinoExe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $summary.pid = $process.Id
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        throw "Task-owned Rhino PID $($process.Id) timed out and was stopped."
    }
    $process.Refresh()
    $summary.exitCode = $process.ExitCode
    if ($process.ExitCode -ne 0) { throw "Rhino exited with code $($process.ExitCode)." }
    $casePath = Join-Path $run 'hidden-view-redraw.json'
    if (-not (Test-Path -LiteralPath $casePath)) { throw 'The host wrote no diagnostic result.' }
    $case = [IO.File]::ReadAllText($casePath) | ConvertFrom-Json
    $summary.result = $casePath
    $summary.status = $case.status
    if ($case.status -ne 'callback_observed') { $summary.reason = $case.reason }
} catch { $summary.error = $_.Exception.ToString() }
finally {
    $path = Join-Path $run 'summary.json'
    [IO.File]::WriteAllText($path + '.tmp', ($summary | ConvertTo-Json -Depth 6))
    Move-Item -LiteralPath ($path + '.tmp') -Destination $path
    Write-Output "Summary: $path"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'callback_observed') { exit 2 }
