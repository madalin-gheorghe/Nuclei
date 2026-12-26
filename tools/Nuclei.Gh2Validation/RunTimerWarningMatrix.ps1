[CmdletBinding()]
param(
    [ValidateSet('locked-direct','unlocked-direct','no-timer','native-gh2','shared-active','indirect-active','multiple-mixed','manual-direct','locked-shared')][string]$Case = 'locked-direct',
    [ValidateRange(30,300)][int]$TimeoutSeconds = 120,
    [ValidateRange(2,20)][int]$IdleSeconds = 5,
    [string]$Gh1Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows'))),
    [string]$Gh2Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows')))
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\timer-warning-' + [guid]::NewGuid().ToString('N'))
$gh1 = Join-Path $run 'gh1'; $gh2 = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object { $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)' } | Copy-Item -Destination (Join-Path $gh1 'Libraries')
Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
$shared1 = Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.gha') -Algorithm SHA256
$shared2 = Get-FileHash (Join-Path $gh2 'Nuclei4.dll') -Algorithm SHA256
$gpu1 = Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256
$gpu2 = Get-FileHash (Join-Path $gh2 'Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256
if ($shared1.Hash -ne $shared2.Hash -or $gpu1.Hash -ne $gpu2.Hash) { throw 'Staged shared or GPU binaries differ.' }
$original = Join-Path $repo 'examples\v4\01_Slime Intro.gh'
$sourceHash = Get-FileHash -LiteralPath $original -Algorithm SHA256
Copy-Item -LiteralPath $original -Destination $run
$env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
$env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $run 'gh1-identity.log'
$env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $run 'gh2-identity.log'
$env:NUCLEI_TIMER_IDLE_ROOT = $run
$env:NUCLEI_TIMER_IDLE_SECONDS = [string]$IdleSeconds
$env:NUCLEI_TIMER_MATRIX_CASE = $Case
$include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
$before = [IO.File]::ReadAllBytes($include)
$summary = @{ status = 'blocked'; run = $run; case = $Case; scope = 'timer warning-policy capture; compare separately';
    original = @{ path = $original; sha256 = $sourceHash.Hash }; shared = $shared1.Hash; gpu = $gpu1.Hash;
    candidate = (Get-FileHash (Join-Path $gh2 'Nuclei4.GH2.rhp') -Algorithm SHA256).Hash;
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Case $Case -TimeoutSeconds $TimeoutSeconds -IdleSeconds $IdleSeconds -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`"" }
try {
    [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
    function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
    # No _Exit in the macro: the probe needs the Rhino idle loop to run.
    $macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'timer_warning_matrix_probe.py')
    $process = Start-Process -FilePath 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiGh2TimerWarningProbe','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
    $summary.pid = $process.Id
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $summary.reason = 'Runner-owned Rhino timed out'; $progress = Join-Path $run 'progress.txt'
        if (Test-Path $progress) { $summary.lastStage = [IO.File]::ReadAllText($progress) }
    } elseif (Test-Path (Join-Path $run 'timer-idle.json')) {
        $summary.result = [IO.File]::ReadAllText((Join-Path $run 'timer-idle.json')) | ConvertFrom-Json
        $summary.status = $summary.result.status
        $gh1Identity = [IO.File]::ReadAllText((Join-Path $run 'gh1-identity.log'))
        $gh2Identity = [IO.File]::ReadAllText((Join-Path $run 'gh2-identity.log'))
        $expectedGh1 = Join-Path $gh1 'Libraries\Nuclei4.gha'
        $expectedGpu = Join-Path $gh1 'Libraries\Nuclei4.Gpu.D3D11.dll'
        $expectedAdapter = Join-Path $gh2 'Nuclei4.GH2.rhp'
        if (([regex]::Matches($gh1Identity, 'PROXY=True OBJECT=True')).Count -ne 3 -or
            -not $gh1Identity.Contains('LOCATION=' + $expectedGh1 + ' MVID=') -or
            -not $gh2Identity.Contains('ASSEMBLY=Nuclei4 LOCATION=' + $expectedGh1 + ' MVID=') -or
            -not $gh2Identity.Contains('ASSEMBLY=Nuclei4.Gpu.D3D11 LOCATION=' + $expectedGpu + ' MVID=') -or
            -not $gh2Identity.Contains('ASSEMBLY=Nuclei4.GH2 LOCATION=' + $expectedAdapter + ' MVID=')) {
            $summary.status = 'blocked'; $summary.reason = 'Loaded candidate identity did not match staged binaries.'
        }
    } else { $summary.reason = 'No timer-idle result was written.' }
} catch { $summary.reason = $_.Exception.ToString() }
finally {
    [IO.File]::WriteAllBytes($include, $before)
    if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { $summary.status = 'blocked'; $summary.reason = 'GH2 discovery restoration failed.' }
    if ((Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash -ne $sourceHash.Hash) { $summary.status = 'blocked'; $summary.reason = 'Original archive changed.' }
    [IO.File]::WriteAllText((Join-Path $run 'summary.json.tmp'), (ConvertTo-Json -InputObject $summary -Depth 14), [Text.Encoding]::UTF8)
    Move-Item -LiteralPath (Join-Path $run 'summary.json.tmp') -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'observed') { exit 2 }
