param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$file=(Get-Item -LiteralPath $Path).FullName
$rows=@()
if([IO.Path]::GetExtension($file) -eq '.gh'){
 Add-Type -Path 'C:/Program Files/Rhino 9/Plug-ins/Grasshopper/GH_IO.dll'
 $a=[GH_IO.Serialization.GH_Archive]::new()
 if(!$a.ReadFromFile($file)){throw 'GH1 read failed'}
 foreach($b in $a.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks){
  if($b.GetGuid('GUID') -ne [guid]'57da07bd-ecab-415d-9d86-af36d7073abc'){continue}
  $o=$b.FindChunk('Container');$n=$o.FindChunk('Attributes')
  if(!$n -or !$n.ItemExists('Bounds')){continue}
  $box=$n.GetDrawingRectangleF('Bounds')
  $rows+=@{id=$o.GetGuid('InstanceGuid').ToString();name=$o.GetString('NickName');x=[double]$box.X;y=[double]$box.Y;width=[double]$box.Width;height=[double]$box.Height}
 }
}else{
 Add-Type -Path 'C:/Program Files/Rhino 9/Plug-ins/Grasshopper2/net8.0/GrasshopperIO.dll'
 $z=[IO.Compression.ZipFile]::OpenRead($file)
 try{$s=$z.GetEntry('Document.root').Open();try{$r=[GrasshopperIO.IO]::ReadNodeFromStream($s,$null)}finally{$s.Dispose()}}finally{$z.Dispose()}
 foreach($b in $r.FindNode('Objects').Nodes){
  if($b.FindItem('name').RawData -cne 'Grasshopper2.Parameters.Special.NumberSliderObject'){continue}
  $o=$b.FindNode('obj');$c=$o.FindNode('CustomValues');$v=@{}
  for($i=0;$i -lt [int]$c.FindItem('Count').RawData;$i++){$v[$c.FindItem([GrasshopperIO.Name]::new('Key',$i)).RawData]=$c.FindItem([GrasshopperIO.Name]::new('Val',$i)).RawData}
  $box=$v['Attr.Bounds']
  $rows+=@{id=$o.FindItem('id').RawData.ToString();name=[string]$o.FindItem('UserName').RawData;x=[double]$box[0];y=[double]$box[1];width=[double]$box[2];height=[double]$box[3];hostingWidth=[double]$v['HostingWidth']}
 }
}
$rows|ConvertTo-Json -Depth 3
