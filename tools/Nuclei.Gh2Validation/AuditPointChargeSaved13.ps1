[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputPath)
$ErrorActionPreference='Stop';Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$aggregate=Join-Path $repo 'development\gh2-validation\scratch\fd3-mode-aggregate-20261202'
$summary=Get-Content (Join-Path $aggregate 'summary.json') -Raw | ConvertFrom-Json
$name='13_Vector Fields 2';$source=Join-Path $repo ('examples\v4\'+$name+'.gh')
$report=@{status='blocked';reason=$null;scope='serialized GH1 Point Charge persistent inputs versus converted and reopened GH2';candidate=$summary.candidate;source=$source;ports=@();limits=@('Persistent data and connection counts only; connected effective values and field behavior are separate.','GH1 object type and target mapping rely on independent topology evidence.')}
try {
 if($summary.candidate -ne 'FD3E82096DD23C9C4766CBB615F137B4BBDD0D9672F81D61F57742033AE90F3C'){throw 'candidate differs'}
 $entries=@($summary.originals|Where-Object {[IO.Path]::GetFileName($_.path) -eq ($name+'.gh')})
 $before=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
 if($entries.Count -ne 1 -or $before -ne $entries[0].sha256){throw 'source hash differs'}
 $report.source_sha256=$before
 $case=Get-Content (Join-Path $aggregate ('case-'+$name+'.json')) -Raw | ConvertFrom-Json
 $caseAudit=Get-Content (Join-Path $aggregate ($name+'-persistent-comparison.json')) -Raw | ConvertFrom-Json
 if($caseAudit.topology_status -ne 'pass'){throw 'independent topology check absent'}
 $sourceId='2d45459c-ea43-498c-a8de-5bf0597a78f7'
 $sourceObjects=@($case.gh1_inventory|Where-Object {$_.id -eq $sourceId -and $_.type -eq 'FieldComponents.CreatePointCharge'})
 $targetObjects=@($case.gh2_inventory|Where-Object {$_.type -eq 'Nuclei4.GH2.Gh2LegacyPointCharge'})
 if($sourceObjects.Count -ne 1 -or $targetObjects.Count -ne 1){throw 'component identity ambiguous'}
 $report.source_instance=$sourceId;$report.target_instance=$targetObjects[0].id
 $asm=[Reflection.Assembly]::LoadFrom('C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll')
 $archive=[Activator]::CreateInstance($asm.GetType('GH_IO.Serialization.GH_Archive'))
 if(-not $archive.ReadFromFile($source)){throw 'archive read failed'}
 $objects=$archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects')
 $found=@($objects.Chunks|Where-Object {$c=$_.FindChunk('Container');$null -ne $c -and $c.ItemExists('InstanceGuid') -and $c.GetGuid('InstanceGuid').ToString() -eq $sourceId})
 if($found.Count -ne 1 -or $found[0].GetGuid('GUID').ToString() -ne 'cffdbaf3-8d33-4b38-9cad-c264af9fc3f4'){throw 'serialized GUID/instance differs'}
 $container=$found[0].FindChunk('Container');$expectedNames=@('Point','Charge','Decay','Bounds')
 for($i=0;$i -lt 4;$i++){
  $port=$container.FindChunk('param_input',$i)
  if($null -eq $port -or $port.GetString('Name') -ne $expectedNames[$i] -or $port.GetGuid('InstanceGuid').ToString() -ne $sourceObjects[0].ports.Input[$i].id){throw "GH1 port identity differs: $i"}
  $pd=$port.FindChunk('PersistentData');$branches=@()
  if($null -ne $pd){
   $bs=@($pd.Chunks|Where-Object Name -eq 'Branch')
   if($pd.GetInt32('Count') -ne $bs.Count){throw 'branch count differs'}
   foreach($branch in $bs){
    $branchPath=$branch.GetString('Path');if($branchPath -ne '{0}'){throw 'unsupported branch path'}
    $items=@($branch.Chunks|Where-Object Name -eq 'Item')
    if($branch.GetInt32('Count') -ne $items.Count){throw 'item count differs'}
    $vals=@();foreach($value in $items){if(-not $value.ItemExists('number')){throw 'unsupported GH1 value'};$vals+=@{kind='number';value=($value.GetDouble('number').ToString('R',[Globalization.CultureInfo]::InvariantCulture))}}
    $branches+=@{path=@(0);items=$vals}
   }
  }
  $connected=$port.GetInt32('SourceCount')
  $phaseResults=@()
  foreach($phase in @('gh2_converted_persistent_snapshot','gh2_reopened_persistent_snapshot')){
   $objects=@($case.$phase.objects|Where-Object id -eq $targetObjects[0].id)
   if($objects.Count -ne 1){throw 'GH2 snapshot object missing'}
   $dest=$objects[0].inputs[$i]
   if($dest.name -ne $expectedNames[$i] -or @($dest.sources).Count -ne $connected -or $dest.tree.state -ne 'captured'){throw 'GH2 port mismatch'}
   $targetBranches=@($dest.tree.branches)
   if($targetBranches.Count -ne $branches.Count){throw 'saved branch count mismatch'}
   for($j=0;$j -lt $branches.Count;$j++){
    if(@($targetBranches[$j].path).Count -ne 1 -or $targetBranches[$j].path[0] -ne 0 -or @($targetBranches[$j].items).Count -ne @($branches[$j].items).Count){throw 'saved tree shape mismatch'}
    for($k=0;$k -lt @($branches[$j].items).Count;$k++){
     $v=$targetBranches[$j].items[$k]
     if($v.kind -ne 'number' -or [double]::Parse($v.value,[Globalization.CultureInfo]::InvariantCulture) -ne [double]::Parse($branches[$j].items[$k].value,[Globalization.CultureInfo]::InvariantCulture)){throw 'saved typed number mismatch'}
    }
   }
   $phaseResults+=@{phase=$phase;status='match'}
  }
  $report.ports+=@{index=$i;name=$expectedNames[$i];source_count=$connected;gh1_branches=$branches;gh2=$phaseResults}
 }
 if((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $before){throw 'source changed during read'}
 $report.status='pass_saved_inputs_only'
}catch{$report.reason=$_.Exception.ToString()}
[IO.File]::WriteAllText([IO.Path]::GetFullPath($OutputPath),(ConvertTo-Json -InputObject $report -Depth 20),[Text.UTF8Encoding]::new($false))
Write-Output "$($report.status) $($report.reason)"
if($report.status -ne 'pass_saved_inputs_only'){exit 2}
