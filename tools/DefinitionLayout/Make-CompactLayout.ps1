#requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$ManifestPath,
      [ValidateRange(0.7,1.0)][double]$HorizontalScale=0.92,
      [string]$RhinoDirectory='C:\Program Files\Rhino 9')
$ErrorActionPreference='Stop'
$file=(Get-Item -LiteralPath $Path).FullName
$entries=@()
if([IO.Path]::GetExtension($file) -eq '.gh'){
    Add-Type -Path (Join-Path $RhinoDirectory 'Plug-ins/Grasshopper/GH_IO.dll')
    $archive=[GH_IO.Serialization.GH_Archive]::new()
    if(!$archive.ReadFromFile($file)){throw 'Cannot read GH1 file.'}
    foreach($blob in $archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks){
        $obj=$blob.FindChunk('Container')
        if(!$obj){continue}
        $attrs=$obj.FindChunk('Attributes')
        if(!$attrs -or !$attrs.ItemExists('Bounds') -or !$attrs.ItemExists('Pivot')){continue}
        $box=$attrs.GetDrawingRectangleF('Bounds')
        $entries+=@{id=$obj.GetGuid('InstanceGuid').ToString();name=$obj.GetString('NickName');type=$blob.GetString('Name');x=[double]$box.X;y=[double]$box.Y;w=[double]$box.Width;h=[double]$box.Height}
    }
} elseif([IO.Path]::GetExtension($file) -eq '.ghz'){
    Add-Type -Path (Join-Path $RhinoDirectory 'Plug-ins/Grasshopper2/net8.0/GrasshopperIO.dll')
    $zip=[IO.Compression.ZipFile]::OpenRead($file)
    try{$stream=$zip.GetEntry('Document.root').Open();try{$root=[GrasshopperIO.IO]::ReadNodeFromStream($stream,$null)}finally{$stream.Dispose()}}finally{$zip.Dispose()}
    foreach($blob in $root.FindNode('Objects').Nodes){
        $obj=$blob.FindNode('obj')
        if(!$obj){continue}
        $values=$obj.FindNode('CustomValues')
        if(!$values){continue}
        $bounds=$null;$pivot=$null
        for($i=0;$i -lt [int]$values.FindItem('Count').RawData;$i++){
            $key=$values.FindItem([GrasshopperIO.Name]::new('Key',$i)).RawData
            if($key -eq 'Attr.Bounds'){$bounds=$values.FindItem([GrasshopperIO.Name]::new('Val',$i)).RawData}
            if($key -eq 'Attr.Pivot'){$pivot=$values.FindItem([GrasshopperIO.Name]::new('Val',$i)).RawData}
        }
        if(!$bounds -or !$pivot){continue}
        $entries+=@{id=$obj.FindItem('id').RawData.ToString();name=$obj.FindItem('UserName').RawData;type=$blob.FindItem('name').RawData;x=[double]$bounds[0];y=[double]$bounds[1];w=[double]$bounds[2];h=[double]$bounds[3]}
    }
}else{throw 'Supported formats are .gh and .ghz.'}
if(!$entries.Count){throw 'No objects with saved canvas bounds.'}
$entries|ConvertTo-Json -Depth 3 | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($ManifestPath,'.inventory.json')) -Encoding utf8
$left=($entries.x|Measure-Object -Minimum).Minimum
$manifest=@($entries|ForEach-Object {@{id=$_.id;x=[math]::Round($left+($_.x-$left)*$HorizontalScale,2);y=$_.y}})
$manifest|ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $ManifestPath -Encoding utf8
$preview=[IO.Path]::ChangeExtension($ManifestPath,'svg')
$minY=($entries.y|Measure-Object -Minimum).Minimum
$width=[math]::Ceiling(($entries|ForEach-Object {$left+($_.x-$left)*$HorizontalScale+$_.w}|Measure-Object -Maximum).Maximum-$left+40)
$height=[math]::Ceiling(($entries|ForEach-Object {$_.y+$_.h}|Measure-Object -Maximum).Maximum-$minY+40)
$draw=[Text.StringBuilder]::new()
$null=$draw.AppendLine("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 $width $height' width='$width' height='$height'><rect width='100%' height='100%' fill='#e9e9e9'/>")
foreach($entry in $entries){
    $x=[math]::Round(($entry.x-$left)*$HorizontalScale+20,2)
    $y=[math]::Round($entry.y-$minY+20,2)
    $w=[math]::Max(20,$entry.w)
    $h=[math]::Max(14,$entry.h)
    $label=[Security.SecurityElement]::Escape([string]$entry.name)
    $null=$draw.AppendLine("<rect x='$x' y='$y' width='$w' height='$h' rx='4' fill='#d7d0e7' stroke='#6d627c' stroke-width='1'/><text x='$($x+5)' y='$($y+14)' font-family='Arial' font-size='11' fill='#29242f'>$label</text>")
}
$null=$draw.AppendLine('</svg>')
[IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($preview),$draw.ToString())
[pscustomobject]@{Objects=$entries.Count;Manifest=$ManifestPath}
