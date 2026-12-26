[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$CaptureRun, [switch]$SelfTest)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
function Resolve-Gh1Mode([string]$Kind, [bool]$Minimum, [bool]$Maximum, [bool]$Average) {
    $count = [int]$Minimum + [int]$Maximum + [int]$Average
    if ($count -gt 1 -or ($Kind -eq 'union' -and $count -eq 0)) {
        return @{ status='unsupported'; reason='Inconsistent or absent exclusive GH1 menu selection' }
    }
    $expected = if ($Kind -eq 'union') { if ($Minimum) {1} elseif ($Maximum) {2} else {0} }
                else { if ($Minimum) {0} elseif ($Maximum) {1} elseif ($Average) {2} else {-1} }
    return @{ status='resolved'; expected=$expected }
}
if ($SelfTest) {
    if ((Resolve-Gh1Mode 'attractor' $true $true $false).status -ne 'unsupported' -or
        (Resolve-Gh1Mode 'union' $false $false $false).status -ne 'unsupported' -or
        (Resolve-Gh1Mode 'union' $false $true $false).expected -ne 2 -or
        (Resolve-Gh1Mode 'attractor' $false $false $false).expected -ne -1) { throw 'Mode self-test failed.' }
    Write-Output 'Mode self-test passed.'
    exit 0
}
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$capture = [IO.Path]::GetFullPath($CaptureRun)
$run = Join-Path $repo ('development\gh2-validation\scratch\archive-mode-audit-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $run | Out-Null
$report = @{ status='blocked'; scope='GH1 serialized attractor/union menu modes versus converted and reopened GH2 mode inputs';
    limits='Mode-value equivalence only; malformed multi-flag GH1 states, output behavior, timer scheduling and saved data remain separate';
    capture=$capture; modes=@(); timers=@(); originals=@();
    replay="powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -CaptureRun `"$capture`"" }
try {
    $summary = [IO.File]::ReadAllText((Join-Path $capture 'summary.json')) | ConvertFrom-Json
    if (-not $summary.candidate) { throw 'Candidate identity missing.' }
    $report.candidate = $summary.candidate
    $archiveAsm = [Reflection.Assembly]::LoadFrom('C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll')
    $modeTypes = @{
        '0e3c0d1c-1057-4f08-9368-a0078a3d9d35'='Nuclei4.Voxels_OR';
        'a0ac8ea3-c26e-4852-8e48-e507d0cc6132'='Nuclei4.Voxel_Attractor_Point';
        '59741edd-30fb-42a7-93cb-26f7dee3e03b'='Nuclei4.Voxel_Attractor_Curve';
        '6bb5c231-45a2-4fd8-8698-93da2b8631aa'='Nuclei4.Voxel_Attractor_Mesh'
    }
    $files = @(Get-ChildItem -LiteralPath (Join-Path $repo 'examples\v4') -Filter '*.gh' -File | Sort-Object Name)
    if ($files.Count -ne 18) { throw 'Expected exactly 18 source archives.' }
    foreach ($file in $files) {
        $entries = @($summary.originals | Where-Object { [IO.Path]::GetFullPath($_.path) -eq $file.FullName })
        if ($entries.Count -ne 1) { throw "Missing or ambiguous source identity: $($file.Name)" }
        $before = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if ($before -ne $entries[0].sha256) { throw "Source archive hash differs: $($file.Name)" }
        $case = [IO.File]::ReadAllText((Join-Path $capture ('case-' + $file.BaseName + '.json'))) | ConvertFrom-Json
        $audit = [IO.File]::ReadAllText((Join-Path $capture ($file.BaseName + '-persistent-comparison.json'))) | ConvertFrom-Json
        if ($audit.topology_status -ne 'pass') { throw "Independent topology mapping did not pass: $($file.Name)" }
        $archive = [Activator]::CreateInstance($archiveAsm.GetType('GH_IO.Serialization.GH_Archive'))
        if (-not $archive.ReadFromFile($file.FullName)) { throw "GH_IO could not read: $($file.Name)" }
        $definition = $archive.GetRootNode.FindChunk('Definition')
        if ($null -eq $definition) { throw 'Missing definition chunk.' }
        $objects = $definition.FindChunk('DefinitionObjects')
        if ($null -eq $objects) { throw 'Missing definition objects.' }
        foreach ($entry in $objects.Chunks) {
            $guid = if ($entry.ItemExists('GUID')) { $entry.GetGuid('GUID').ToString() } else { '' }
            $isMode = $modeTypes.ContainsKey($guid)
            $container = $entry.FindChunk('Container')
            if ($null -eq $container -or -not $container.ItemExists('InstanceGuid')) {
                if ($isMode) { throw 'A mode component lacks its serialized instance identity.' }
                continue
            }
            $id = $container.GetGuid('InstanceGuid').ToString()
            $source = @($case.gh1_inventory | Where-Object id -eq $id)
            if ($source.Count -ne 1) {
                if ($isMode) { throw "Mode component is missing or ambiguous in host inventory: $id" }
                continue
            }
            if ($source[0].type -eq 'Grasshopper.Kernel.Special.GH_Timer') {
                $targets = @($container.Items | Where-Object Name -eq 'Target' | ForEach-Object { $_.InternalData.ToString() })
                $solvers = @($case.gh1_inventory | Where-Object type -eq 'Nuclei4.SolverGPU')
                if ($solvers.Count -ne 1) { throw 'Timer has ambiguous GH1 solver.' }
                $report.timers += @{ case=$file.BaseName; source_id=$id;
                    locked=if($container.ItemExists('Locked')){$container.GetBoolean('Locked')}else{$null};
                    targets=$targets; targets_solver=($targets -contains $solvers[0].id);
                    status='recorded_only'; note='Timer scheduling versus GH2 Run requires host lifecycle comparison.' }
                continue
            }
            if (-not $isMode) { continue }
            if ($source[0].type -ne $modeTypes[$guid]) { throw "Source type differs from serialized mode GUID: $id" }
            $kind = if ($source[0].type -eq 'Nuclei4.Voxels_OR') { 'union' } else { 'attractor' }
            # Defaults below come from the GH1 Read methods, not the GH2 migrator.
            $minimum = if ($container.ItemExists('Minimum')) { $container.GetBoolean('Minimum') } else { $kind -eq 'attractor' }
            $maximum = if ($container.ItemExists('Maximum')) { $container.GetBoolean('Maximum') } else { $false }
            $average = if ($container.ItemExists('Average')) { $container.GetBoolean('Average') } else { $kind -eq 'union' }
            $record = @{case=$file.BaseName; kind=$kind; source_id=$id; source_type=$source[0].type;
                flags=@{minimum=$minimum; maximum=$maximum; average=$average}; status='blocked'}
            $report.modes += $record
            $resolved = Resolve-Gh1Mode $kind $minimum $maximum $average
            if ($resolved.status -eq 'unsupported') {
                $record.status='unsupported'; $record.reason=$resolved.reason; continue
            }
            $expected = $resolved.expected
            $matches = @($audit.ports | Where-Object { $_.mapping.source_id -eq $id })
            if ($matches.Count -eq 0) { throw "Missing independent object map: $id" }
            $ids = @($matches | ForEach-Object { $_.mapping.target_id } | Sort-Object -Unique)
            if ($ids.Count -ne 1) { throw "Ambiguous independent object map: $id" }
            $record.target_id = $ids[0]; $record.expected = $expected
            $portName = if ($kind -eq 'union') { 'Merge Mode' } else { 'Distance Mode' }
            foreach ($phase in @('gh2_converted_persistent_snapshot','gh2_reopened_persistent_snapshot')) {
                $targets = @($case.$phase.objects | Where-Object id -eq $ids[0])
                if ($targets.Count -ne 1) { throw "Missing target object in $phase" }
                $ports = @($targets[0].inputs | Where-Object name -eq $portName)
                if ($ports.Count -ne 1 -or @($ports[0].sources).Count -ne 0) { throw "Missing/connected $portName input" }
                $tree = $ports[0].tree
                if ($tree.state -ne 'captured' -or @($tree.branches).Count -ne 1 -or
                    @($tree.branches[0].path).Count -ne 1 -or $tree.branches[0].path[0] -ne 0 -or
                    @($tree.branches[0].items).Count -ne 1 -or $tree.branches[0].items[0].kind -ne 'integer') {
                    throw "Unsupported $portName saved tree schema"
                }
                $record[$phase] = [int]$tree.branches[0].items[0].value
            }
            $record.status = if ($record.gh2_converted_persistent_snapshot -eq $expected -and
                                $record.gh2_reopened_persistent_snapshot -eq $expected) { 'match' } else { 'mismatch' }
        }
        $after = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if ($after -ne $before) { throw "Source changed while reading: $($file.Name)" }
        $report.originals += @{path=$file.FullName; sha256=$before}
    }
    $report.status = if (@($report.modes | Where-Object status -eq 'mismatch').Count -gt 0) {'mismatch'}
                     elseif (@($report.modes | Where-Object status -ne 'match').Count -gt 0) {'partial'} else {'pass_modes_only'}
} catch { $report.reason = $_.Exception.ToString() }
finally {
    $json = ConvertTo-Json -InputObject $report -Depth 12
    [IO.File]::WriteAllText((Join-Path $run 'summary.json.tmp'), $json, [Text.Encoding]::UTF8)
    Move-Item -LiteralPath (Join-Path $run 'summary.json.tmp') -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($report.replay)"
}
if ($report.status -ne 'pass_modes_only') { exit 2 }
