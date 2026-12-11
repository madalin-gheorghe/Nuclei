#requires -Version 7.4
param([Parameter(Mandatory)][string]$Path,[switch]$Json)
$ErrorActionPreference = 'Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll'
$archive = [GH_IO.Serialization.GH_Archive]::new()
if (!$archive.ReadFromFile((Get-Item -LiteralPath $Path).FullName)) { throw 'Cannot read GH1 file.' }
$objects = @{}
$groups = @()
foreach ($blob in $archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks) {
    $obj = $blob.FindChunk('Container')
    if (!$obj) { continue }
    $id = $obj.GetGuid('InstanceGuid').ToString()
    $attr = $obj.FindChunk('Attributes')
    $bounds = if ($attr -and $attr.ItemExists('Bounds')) { $attr.GetDrawingRectangleF('Bounds') } else { $null }
    $row = [pscustomobject]@{id=$id;name=$obj.GetString('NickName');type=$blob.GetString('Name');
        x=$(if($bounds){[double]$bounds.X});y=$(if($bounds){[double]$bounds.Y});
        w=$(if($bounds){[double]$bounds.Width});h=$(if($bounds){[double]$bounds.Height})}
    $objects[$id] = $row
    if ($row.type -eq 'Group') {
        $members = @()
        for ($i=0; $i -lt $obj.GetInt32('ID_Count'); $i++) { $members += $obj.GetGuid('ID',$i).ToString() }
        $groups += [pscustomobject]@{id=$id;name=$row.name;members=$members}
    }
}
$result = @(foreach ($group in $groups) {
    $controls = @($group.members | ForEach-Object {$objects[$_]} | Where-Object {$_ -and $_.type -in @('Number Slider','Boolean Toggle')})
    if (!$controls.Count) { continue }
    [pscustomobject]@{group=$group.name;groupId=$group.id;controls=@($controls | Sort-Object y | Select-Object id,name,type,x,y,w,h);
        minY=($controls|Measure-Object y -Minimum).Minimum;maxY=($controls|ForEach-Object{$_.y+$_.h}|Measure-Object -Maximum).Maximum}
})
if ($Json) { $result | ConvertTo-Json -Depth 8 } else { $result }
