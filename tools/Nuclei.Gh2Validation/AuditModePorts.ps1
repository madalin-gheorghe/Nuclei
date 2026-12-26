$ErrorActionPreference='Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper2\net8.0\GrasshopperIO.dll'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$paths=@(Get-ChildItem "$repo\development\gh2-validation\scratch\interface-all-3264d6829ad7409a87aabc2dd210f7fc" -Filter '*.interfaces.ghz' | Select-Object -ExpandProperty FullName)
$paths+=@(Get-ChildItem "$repo\development\gh2-layouts\scratch" -ErrorAction SilentlyContinue -Recurse -Filter '*.ghz' | Select-Object -ExpandProperty FullName)
$paths+="$repo\src\v4\Nuclei4.GH2\Examples\Slime_Intro.ghz"
function Value($node,$key){if(!$node){return $null};$v=$node.FindItem([GrasshopperIO.Name]::new($key));if($v){return $v.RawData};return $null}
$rows=@()
foreach($path in $paths){
 $zip=[IO.Compression.ZipFile]::OpenRead($path);$stream=$zip.GetEntry('Document.root').Open()
 try{$root=[GrasshopperIO.IO]::ReadNodeFromStream($stream,$null)}finally{$stream.Dispose();$zip.Dispose()}
 foreach($blob in $root.FindNode([GrasshopperIO.Name]::new('Objects')).Nodes){
  $obj=$blob.FindNode([GrasshopperIO.Name]::new('obj'));if(!$obj){continue}
  $params=$obj.FindNode([GrasshopperIO.Name]::new('Parameters'));if(!$params){continue}
  $ins=$params.FindNode([GrasshopperIO.Name]::new('in'))
  foreach($port in $ins.Nodes){
   $name=Value ($port.FindNode([GrasshopperIO.Name]::new('Nomen'))) 'Name'
   if($name -notin 'Distance Mode','Merge Mode'){continue}
   $persistent=$port.FindNode([GrasshopperIO.Name]::new('PersistentData'))
   $values=@();if($persistent){foreach($branch in $persistent.Nodes){if($branch.Name.ToString().StartsWith('β')){$values+=@(Value $branch 'ι')}}}
   $ids=@(Value ($port.FindNode([GrasshopperIO.Name]::new('Inputs'))) 'Ids') | Where-Object {$_}
   $rows+=@{path=$path;component=(Value $blob 'name');componentId=(Value $obj 'id').ToString();input=$name;portId=(Value $port 'id').ToString();values=$values;wires=$ids}
  }
 }
}
$out="$repo\development\gh2-validation\scratch\menu-parity-20261202\mode-input-inventory.json"
$rows | ConvertTo-Json -Depth 8 | Set-Content $out -Encoding utf8
Write-Output "$($paths.Count) definitions; $($rows.Count) mode ports; $(@($rows | Where-Object {$_.wires.Count -gt 0}).Count) wired mode ports. $out"
