[CmdletBinding()]
param(
    [ValidateRange(3,30)][int]$CalibrationGh1 = 3,
    [ValidateRange(1,30)][int]$HeldoutPairs = 3,
    [ValidateRange(30,600)][int]$TimeoutSeconds = 180,
    [string]$Gh1Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows'))),
    [string]$Gh2Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows'))),
    [string]$RhinoExe = 'C:\Program Files\Rhino 9\System\Rhino.exe',
    [Parameter(Mandatory=$true)][string]$PythonExe
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\starter-independent-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $run | Out-Null
$shared1 = (Get-FileHash (Join-Path $Gh1Source 'Nuclei4.gha') -Algorithm SHA256).Hash
$shared2 = (Get-FileHash (Join-Path $Gh2Source 'Nuclei4.dll') -Algorithm SHA256).Hash
$gpu1 = (Get-FileHash (Join-Path $Gh1Source 'Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256).Hash
$gpu2 = (Get-FileHash (Join-Path $Gh2Source 'Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256).Hash
if ($shared1 -ne $shared2 -or $gpu1 -ne $gpu2) { throw 'Candidate shared or GPU binaries differ.' }
$adapter = (Get-FileHash (Join-Path $Gh2Source 'Nuclei4.GH2.rhp') -Algorithm SHA256).Hash
$scripts = @('RunStarterIndependent.ps1','analyze_starter_independent.py','gh1_prepare.py','gh1_registry.py','gh1_tiny_probe.py','gh2_identity.py','gh2_tiny_probe.py','capture_packing.py','compare.py')
$scriptHashes = @($scripts | ForEach-Object { $h=Get-FileHash (Join-Path $PSScriptRoot $_) -Algorithm SHA256; @{path=$h.Path;sha256=$h.Hash} })
$gpuInventory = @()
try { $gpuInventory = @(Get-CimInstance Win32_VideoController | ForEach-Object { @{name=$_.Name; driverVersion=$_.DriverVersion; pnpDeviceId=$_.PNPDeviceID} }) } catch { $gpuInventory = @(@{error=$_.Exception.Message}) }
$launches = [Collections.Generic.List[object]]::new()
$plan = @{ calibration_gh1=$CalibrationGh1; heldout_pairs=$HeldoutPairs; repeats_per_launch=3;
    rule='First GH1 calibration launch is fixed anchor; maxima from remaining GH1 calibration launches are frozen before heldout collection; metrics use repeat 1 per process. Descriptive only.';
    schedule='Calibration GH1 first; held-out pairs alternate GH1/GH2 then GH2/GH1.';
    metrics=@('periodic_position_mean','density_mean_abs','support_difference','density_total_difference','support_count_difference');
    frames=@(3,10); mutations=@('position_x_plus_1','density_scale_0_9','remove_10_percent_nonzero') }
$manifest = @{status='in_progress'; scope='independent-launch pilot; never a full parity acceptance'; run=$run; plan=$plan; launches=$launches;
    candidate=@{gh1_shared=$shared1;gh2_shared=$shared2;gh1_gpu=$gpu1;gh2_gpu=$gpu2;gh2_adapter=$adapter}; scripts=$scriptHashes;
    environment=@{os=[Environment]::OSVersion.VersionString; computer=$env:COMPUTERNAME; rhinoFileVersion=(Get-Item $RhinoExe).VersionInfo.FileVersion; gpu=$gpuInventory};
    replay="powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -CalibrationGh1 $CalibrationGh1 -HeldoutPairs $HeldoutPairs -TimeoutSeconds $TimeoutSeconds -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`" -RhinoExe `"$RhinoExe`" -PythonExe `"$PythonExe`"" }
function Save-Manifest {
    [IO.File]::WriteAllText((Join-Path $run 'manifest.json.tmp'), (ConvertTo-Json -InputObject $manifest -Depth 14), [Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath (Join-Path $run 'manifest.json.tmp') -Destination (Join-Path $run 'manifest.json') -Force
}
function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
function Invoke-Launch([string]$HostKind, [string]$Phase) {
    $number = $launches.Count + 1
    $id = '{0:D3}-{1}-{2}' -f $number, $Phase, $HostKind
    $folder = Join-Path $run $id
    $gh1 = Join-Path $folder 'gh1'; $gh2 = Join-Path $folder 'gh2'
    New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
    Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object { $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)' } | Copy-Item -Destination (Join-Path $gh1 'Libraries')
    Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
    if ((Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.gha')).Hash -ne $shared1 -or
        (Get-FileHash (Join-Path $gh2 'Nuclei4.dll')).Hash -ne $shared2 -or
        (Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.Gpu.D3D11.dll')).Hash -ne $gpu1 -or
        (Get-FileHash (Join-Path $gh2 'Nuclei4.Gpu.D3D11.dll')).Hash -ne $gpu2 -or
        (Get-FileHash (Join-Path $gh2 'Nuclei4.GH2.rhp')).Hash -ne $adapter) { throw 'Staged candidate changed during run.' }
    $env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
    $env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $folder 'gh1-identity.log'
    $env:NUCLEI_GH1_RESULT = Join-Path $folder 'gh1-fixture.log'
    $env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $folder 'gh2-identity.log'
    $env:NUCLEI_GH2_RESULT = Join-Path $folder 'gh2-fixture.log'
    $env:NUCLEI_PARITY_RUN_ROOT = $folder; $env:NUCLEI_PARITY_FIXTURE = 'starter'; $env:NUCLEI_PARITY_REPEATS = '3'
    $env:NUCLEI_PARITY_BENCHMARK = '0'
    $entry = @{id=$id;host=$HostKind;phase=$Phase;order=$number;status='starting';folder=$folder;startUtc=[DateTime]::UtcNow.ToString('o');
        staged=@(Get-ChildItem -File (Join-Path $gh1 'Libraries'), $gh2 | Get-FileHash -Algorithm SHA256 | ForEach-Object { @{path=$_.Path;sha256=$_.Hash} }) }
    $launches.Add($entry); Save-Manifest
    $include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
    $before = $null
    try {
        if ($HostKind -eq 'gh1') {
            $macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + (ScriptCommand 'gh1_tiny_probe.py') + '_-Exit _Enter'
            $scheme = 'NucleiStarterIndependentGH1'
        } else {
            $before = [IO.File]::ReadAllBytes($include)
            [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
            $macro = '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'gh2_tiny_probe.py') + '_-Exit _Enter'
            $scheme = 'NucleiStarterIndependentGH2'
        }
        $process = Start-Process -FilePath $RhinoExe -ArgumentList @('/scheme=' + $scheme, '/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
        $entry.pid = $process.Id
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
            throw 'Runner-owned Rhino timed out.'
        }
        $process.Refresh(); $entry.exitCode = $process.ExitCode
        if ($process.ExitCode -ne 0) { throw 'Rhino exited unsuccessfully.' }
        if ($HostKind -eq 'gh1') {
            $identity = [IO.File]::ReadAllText($env:NUCLEI_GH1_REGISTRY_RESULT); $fixture = [IO.File]::ReadAllText($env:NUCLEI_GH1_RESULT)
            if (([regex]::Matches($identity,'PROXY=True OBJECT=True')).Count -ne 3 -or -not $identity.Contains('LOCATION=' + (Join-Path $gh1 'Libraries\Nuclei4.gha') + ' MVID=') -or -not $fixture.Contains('GH1_TINY_CAPTURES=PASS') -or -not $fixture.Contains('LOADED=Nuclei4.Gpu.D3D11 LOCATION=' + (Join-Path $gh1 'Libraries\Nuclei4.Gpu.D3D11.dll') + ' MVID=')) { throw 'GH1 loaded identity or captures invalid.' }
        } else {
            $identity = [IO.File]::ReadAllText($env:NUCLEI_GH2_IDENTITY_RESULT); $fixture = [IO.File]::ReadAllText($env:NUCLEI_GH2_RESULT)
            if (-not $identity.Contains('ASSEMBLY=Nuclei4.GH2 LOCATION=' + (Join-Path $gh2 'Nuclei4.GH2.rhp') + ' MVID=') -or -not $identity.Contains('ASSEMBLY=Nuclei4 LOCATION=' + (Join-Path $gh2 'Nuclei4.dll') + ' MVID=') -or -not $identity.Contains('ASSEMBLY=Nuclei4.Gpu.D3D11 LOCATION=' + (Join-Path $gh2 'Nuclei4.Gpu.D3D11.dll') + ' MVID=') -or -not $fixture.Contains('GH2_TINY_CAPTURES=PASS')) { throw 'GH2 loaded identity or captures invalid.' }
        }
        $captures = @(Get-ChildItem -LiteralPath $folder -Directory -Filter ($HostKind + '-tiny-*'))
        if ($captures.Count -ne 1) { throw 'Capture directory missing or ambiguous.' }
        $entry.capture_folder = $captures[0].FullName; $entry.status = 'captured'
    } catch { $entry.status = 'blocked'; $entry.reason = $_.Exception.ToString(); throw }
    finally {
        if ($null -ne $before) {
            [IO.File]::WriteAllBytes($include, $before)
            if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { $entry.status='blocked'; $entry.reason='GH2 discovery restoration failed.' }
        }
        $entry.endUtc = [DateTime]::UtcNow.ToString('o'); Save-Manifest
    }
    if ($entry.status -ne 'captured') { throw $entry.reason }
    Write-Output "Captured $id"
}
Save-Manifest
try {
    for ($i=0; $i -lt $CalibrationGh1; $i++) { Invoke-Launch 'gh1' 'calibration' }
    & $PythonExe (Join-Path $PSScriptRoot 'analyze_starter_independent.py') (Join-Path $run 'manifest.json') freeze
    if ($LASTEXITCODE -ne 0) { throw 'Calibration freeze failed.' }
    for ($i=0; $i -lt $HeldoutPairs; $i++) {
        if ($i % 2 -eq 0) { Invoke-Launch 'gh1' 'heldout'; Invoke-Launch 'gh2' 'heldout' }
        else { Invoke-Launch 'gh2' 'heldout'; Invoke-Launch 'gh1' 'heldout' }
    }
    & $PythonExe (Join-Path $PSScriptRoot 'analyze_starter_independent.py') (Join-Path $run 'manifest.json') evaluate
    if ($LASTEXITCODE -ne 0) { throw 'Held-out diagnostic failed.' }
    $manifest.status = 'exploratory_not_acceptance'
} catch { $manifest.status = 'blocked'; $manifest.reason = $_.Exception.ToString() }
finally { Save-Manifest; Write-Output "Manifest: $(Join-Path $run 'manifest.json')"; Write-Output "Replay: $($manifest.replay)" }
if ($manifest.status -ne 'exploratory_not_acceptance') { exit 2 }
