$ErrorActionPreference='Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper2\net8.0\GrasshopperIO.dll'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run=Join-Path $repo 'development\gh2-validation\scratch\interface-all-3264d6829ad7409a87aabc2dd210f7fc'
$results=Get-Content "$run\result.json" -Raw | ConvertFrom-Json
function Value($node,$key){if(!$node){return $null};$v=$node.FindItem([GrasshopperIO.Name]::new($key));if($v){return $v.RawData};return $null}
function Label($obj){$label=Value $obj 'UserName';if(!$label){$label=Value ($obj.FindNode([GrasshopperIO.Name]::new('Nomen'))) 'Name'};return $label}
$seen=@{};$rows=@();$index=0
foreach($case in $results.upgrades){
 $fixture=Join-Path $run "old-copy-$index.ghz";$index++
 if(!$case.issue -or $seen.ContainsKey($case.source)){continue};$seen[$case.source]=$true
 $zip=[IO.Compression.ZipFile]::OpenRead($fixture);$stream=$zip.GetEntry('Document.root').Open()
 try{$root=[GrasshopperIO.IO]::ReadNodeFromStream($stream,$null)}finally{$stream.Dispose();$zip.Dispose()}
 $objects=$root.FindNode([GrasshopperIO.Name]::new('Objects')).Nodes
 $map=@{};$solver=$null
 foreach($blob in $objects){
  $obj=$blob.FindNode([GrasshopperIO.Name]::new('obj'));if(!$obj){continue}
  $type=Value $blob 'name';$name=Label $obj;if(!$name){$name=$type}
  $id=Value $obj 'id';if($id){$map[$id.ToString()]=@{name=$name;type=$type}}
  if($type -eq 'Nuclei4.GH2.SolverGpu'){$solver=$obj}
  $params=$obj.FindNode([GrasshopperIO.Name]::new('Parameters'))
  if($params){foreach($side in 'in','out'){foreach($port in $params.FindNode([GrasshopperIO.Name]::new($side)).Nodes){$portId=Value $port 'id';if($portId){$map[$portId.ToString()]=@{name=$name;type=$type;port=(Label $port)}}}}}
 }
 $inputs=$solver.FindNode([GrasshopperIO.Name]::new('Parameters')).FindNode([GrasshopperIO.Name]::new('in'))
 $controls=@()
 foreach($spec in @(@{index=3;name='Step'},@{index=6;name='Pause'})){
  $port=$inputs.FindNode([GrasshopperIO.Name]::new('i',$spec.index));$ids=@(Value ($port.FindNode([GrasshopperIO.Name]::new('Inputs'))) 'Ids') | Where-Object {$_}
  $persistent=$port.FindNode([GrasshopperIO.Name]::new('PersistentData'))
  $branch=if($persistent){$persistent.FindNode([GrasshopperIO.Name]::new('β',0))}else{$null}
  $values=Value $branch 'ι'
  if($case.issue.Contains($spec.name+' port ') -and ($ids.Count -gt 0 -or ($values -and $values[0]))){
   $controls+=@{name=$spec.name;portId=(Value $port 'id').ToString();savedValues=$values;sources=@($ids | ForEach-Object {@{id=$_.ToString();label=$map[$_.ToString()]}})}
  }
 }
 $rows+=@{source=$case.source;fixture=$fixture;controls=$controls;issue=$case.issue}
}
$out=Join-Path $repo 'development\gh2-validation\scratch\run-after-reset-20261202\exception-endpoints.json'
$rows | ConvertTo-Json -Depth 10 | Set-Content $out -Encoding utf8
Get-Content $out -Raw
