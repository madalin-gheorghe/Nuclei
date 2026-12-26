param([string]$OutputPath=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\slime-group-colours-20261202\gh1-palette.json'))))
$ErrorActionPreference='Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$palette=@()
foreach($file in Get-ChildItem -LiteralPath (Join-Path $repo 'examples\v4') -Filter '*.gh'){
 $archive=[GH_IO.Serialization.GH_Archive]::new()
 if(!$archive.ReadFromFile($file.FullName)){throw "Cannot read $($file.FullName)"}
 $objects=$archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects')
 $lookup=@{}
 foreach($blob in $objects.Chunks){
  $container=$blob.FindChunk('Container')
  if($container -and $container.ItemExists('InstanceGuid')){$lookup[$container.GetGuid('InstanceGuid').ToString()]=$container.GetString('Name')}
 }
 foreach($blob in $objects.Chunks){
  $container=$blob.FindChunk('Container')
  if(!$container -or !$container.ItemExists('Colour') -or !$container.ItemExists('ID_Count')){continue}
  $colour=$container.FindItem('Colour')._drawing_color
  $members=@()
  for($index=0;$index -lt $container.GetInt32('ID_Count');$index++){
   $id=$container.GetGuid('ID',$index).ToString()
   if($lookup.ContainsKey($id)){$members+=$lookup[$id]}
  }
  $palette+=@{file=$file.Name;id=$container.GetGuid('InstanceGuid').ToString();name=$container.GetString('NickName');argb=@($colour.A,$colour.R,$colour.G,$colour.B);members=$members}
 }
}
$palette | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutputPath -Encoding utf8
Write-Output "$($palette.Count) group records read directly; no definitions opened in a solver or edited."
