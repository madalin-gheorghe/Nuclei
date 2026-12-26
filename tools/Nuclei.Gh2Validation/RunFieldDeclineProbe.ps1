[CmdletBinding()]
param(
    [ValidateSet('positive','null','throw')][string]$Mode='positive',
    [ValidateRange(60,600)][int]$TimeoutSeconds = 120,
    [string]$Gh1Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows'))),
    [string]$Gh2Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows')))
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run=Join-Path $repo ('development\gh2-validation\scratch\field-decline-' + [guid]::NewGuid().ToString('N'))
$gh1=Join-Path $run 'gh1'; $gh2=Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'),$gh2 | Out-Null
Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object {
    $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)'
} | Copy-Item -Destination (Join-Path $gh1 'Libraries')
Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
$shared1=(Get-FileHash -LiteralPath (Join-Path $gh1 'Libraries\Nuclei4.gha') -Algorithm SHA256).Hash
$shared2=(Get-FileHash -LiteralPath (Join-Path $gh2 'Nuclei4.dll') -Algorithm SHA256).Hash
$gpu1=(Get-FileHash -LiteralPath (Join-Path $gh1 'Libraries\Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256).Hash
$gpu2=(Get-FileHash -LiteralPath (Join-Path $gh2 'Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256).Hash
if ($shared1 -ne $shared2 -or $gpu1 -ne $gpu2) { throw 'Staged shared or GPU binaries differ.' }
$env:NUCLEI_GH1_PRIVATE_ROOT=$gh1
$env:NUCLEI_GH1_REGISTRY_RESULT=Join-Path $run 'gh1-identity.log'
$env:NUCLEI_GH2_IDENTITY_RESULT=Join-Path $run 'gh2-identity.log'
$original=Join-Path $repo 'examples\v4\13_Vector Fields 2.gh'
$sourceHash=(Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
Copy-Item -LiteralPath $original -Destination $run
$probeSource=Join-Path $repo 'development\gh2-validation\scratch\field-decline-plugin\bin\Release\net8.0-windows\FieldDeclineProbe.rhp'
$probeCopy=Join-Path $run 'FieldDeclineProbe.rhp'
Copy-Item -LiteralPath $probeSource -Destination $probeCopy
$env:NUCLEI_FIELD_DECLINE_ROOT=$run
$env:NUCLEI_FIELD_DECLINE_MODE=$Mode
$env:NUCLEI_FIELD_DECLINE_LOG=Join-Path $run 'migrator-invocations.log'
$include=Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
if (-not (Test-Path -LiteralPath $include)) { throw 'GH2 discovery file is absent; probe will not create it.' }
$before=[IO.File]::ReadAllBytes($include)
$summary=@{status='blocked'; scope='reduced example-13 field selection exploratory sample'; run=$run;
    limits='Decline/throw probe; no field behavior or ordered topology claim'; source_sha256=$sourceHash; marker_sha256=(Get-FileHash -LiteralPath $probeCopy -Algorithm SHA256).Hash;
    candidate=(Get-FileHash -LiteralPath (Join-Path $gh2 'Nuclei4.GH2.rhp') -Algorithm SHA256).Hash;
    shared=$shared1; gpu_binary=$gpu1; result=(Join-Path $run 'field-decline-result.json');
    replay="powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TimeoutSeconds $TimeoutSeconds -Mode $Mode -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`""}
try {
    try {
        $summary.device_inventory=@(Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion,PNPDeviceID)
        $summary.cpu_inventory=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors)
        $summary.device_note='System inventory only; selected D3D adapter is not established by this list.'
    } catch { $summary.device_inventory_error=$_.Exception.ToString() }
    [IO.File]::WriteAllText($include,(Join-Path $gh2 'Nuclei4.GH2.rhp')+[Environment]::NewLine+$probeCopy+[Environment]::NewLine)
    function ScriptCommand([string]$name) { return '-_RunPythonScript '+(Join-Path $PSScriptRoot $name)+' _Enter ' }
    $macro=(ScriptCommand 'gh1_prepare.py')+'_Grasshopper '+(ScriptCommand 'gh1_registry.py')+'_GH2 '+(ScriptCommand 'gh2_identity.py')+(ScriptCommand 'field_decline_probe.py')+'_-Exit _Enter'
    $process=Start-Process -FilePath 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiGh2FieldDecline','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
    $summary.pid=$process.Id
    if (-not $process.WaitForExit($TimeoutSeconds*1000)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $summary.reason='Runner-owned Rhino timed out'; $progress=Join-Path $run 'progress.txt'
        if (Test-Path -LiteralPath $progress) { $summary.lastStage=[IO.File]::ReadAllText($progress) }
    } elseif (Test-Path -LiteralPath $summary.result) {
        $gh1Identity=[IO.File]::ReadAllText($env:NUCLEI_GH1_REGISTRY_RESULT)
        $gh2Identity=[IO.File]::ReadAllText($env:NUCLEI_GH2_IDENTITY_RESULT)
        if ($gh1Identity.Contains('ERROR=') -or -not $gh1Identity.Contains((Join-Path $gh1 'Libraries')) -or
            $gh2Identity.Contains('ERROR=') -or -not $gh2Identity.Contains((Join-Path $gh2 'Nuclei4.GH2.rhp'))) {
            throw 'Loaded GH1/GH2 locations did not match staged candidates.'
        }
        $capture=[IO.File]::ReadAllText($summary.result) | ConvertFrom-Json
        $summary.status=$capture.status
        if ($summary.status -ne 'observed') { $summary.reason='Field decline sample blocked; inspect field-decline-result.json.' }
    } else { $summary.reason='Missing field-decline-result.json' }
} catch { $summary.reason=$_.Exception.ToString() }
finally {
    [IO.File]::WriteAllBytes($include,$before)
    if ((Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash -ne $sourceHash) {
        $summary.status='blocked'; $summary.reason='Original archive hash changed during probe.'
    }
    if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include),[byte[]]$before)) {
        $summary.status='blocked'; $summary.reason='GH2 discovery restoration failed.'
    }
    $json=ConvertTo-Json -InputObject $summary -Depth 10
    [IO.File]::WriteAllText((Join-Path $run 'summary.json.tmp'),$json,[Text.Encoding]::UTF8)
    Move-Item -LiteralPath (Join-Path $run 'summary.json.tmp') -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'observed') { exit 2 }
