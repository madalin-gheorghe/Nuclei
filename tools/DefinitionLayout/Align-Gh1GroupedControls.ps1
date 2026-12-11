#requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Path,
      [Parameter(Mandatory)][string]$OutputPath,
      [ValidateSet('Death','DeathAndDivision','Wrap')][string]$Mode)
$ErrorActionPreference = 'Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll'
$archive = [GH_IO.Serialization.GH_Archive]::new()
if (!$archive.ReadFromFile((Get-Item -LiteralPath $Path).FullName)) { throw 'Cannot read GH1 file.' }
$blobs = $archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks
$objects = @{}
$groups = @{}
foreach ($blob in $blobs) {
    $obj = $blob.FindChunk('Container')
    if (!$obj) { continue }
    $id = $obj.GetGuid('InstanceGuid').ToString()
    $objects[$id] = [pscustomobject]@{Blob=$blob;Container=$obj;Type=$blob.GetString('Name');Name=$obj.GetString('NickName')}
    if ($blob.GetString('Name') -eq 'Group') {
        $members = @()
        for ($i=0; $i -lt $obj.GetInt32('ID_Count'); $i++) { $members += $obj.GetGuid('ID',$i).ToString() }
        $groupName = $obj.GetString('NickName')
        if ($groups.ContainsKey($groupName)) { $groups[$groupName] = @($groups[$groupName]) + $members }
        else { $groups[$groupName] = $members }
    }
}
function Bounds($item) { $item.Container.FindChunk('Attributes').GetDrawingRectangleF('Bounds') }
function ShiftControl($item,[double]$dx,[double]$dy) {
    $attr = $item.Container.FindChunk('Attributes')
    $box = $attr.GetDrawingRectangleF('Bounds')
    $box.X += $dx; $box.Y += $dy
    $null = $attr.RemoveItem('Bounds')
    $attr.SetDrawingRectangleF('Bounds',$box)
    if ($attr.ItemExists('Pivot')) {
        $pivot = $attr.GetDrawingPointF('Pivot')
        $pivot.X += $dx; $pivot.Y += $dy
        $null = $attr.RemoveItem('Pivot')
        $attr.SetDrawingPointF('Pivot',$pivot)
    }
}
function AlignAndClear($parentName,$innerName,$toggleName) {
    $parent = @($groups[$parentName] | ForEach-Object {$objects[$_]} | Where-Object {$_})
    $inner = @($groups[$innerName] | ForEach-Object {$objects[$_]} | Where-Object {$_ -and $_.Type -eq 'Number Slider'})
    $sliders = @($parent | Where-Object Type -eq 'Number Slider')
    $toggle = @($parent | Where-Object {$_.Type -eq 'Boolean Toggle' -and $_.Name -eq $toggleName})
    $frequency = @($sliders | Where-Object Name -eq 'Frequency')
    if ($inner.Count -ne 2 -or $toggle.Count -ne 1 -or $frequency.Count -ne 1) { throw "Unexpected controls in $parentName" }
    $edges = @($sliders | ForEach-Object {(Bounds $_).Right})
    $targetEdge = ($edges | Measure-Object -Maximum).Maximum
    foreach ($item in $sliders) { ShiftControl $item ($targetEdge - (Bounds $item).Right) 0 }
    ShiftControl $toggle[0] ($targetEdge - (Bounds $toggle[0]).Right) 0
    foreach ($item in @($inner) + @($frequency[0])) { ShiftControl $item 0 24 }
}
switch ($Mode) {
    'Death' { AlignAndClear 'Particle Death Settings' 'OUTSIDE This Range They Die' 'Die' }
    'DeathAndDivision' {
        AlignAndClear 'Particle Death Settings' 'OUTSIDE This Range They Die' 'Die'
        AlignAndClear 'Particle Division Settings' 'INSIDE This Range They Divide' 'Divide'
    }
    'Wrap' {
        $sliders = @($groups['Voxel Settings Slime'] | ForEach-Object {$objects[$_]} | Where-Object Type -eq 'Number Slider')
        $toggle = @($groups['Voxel Wrap Settings'] | ForEach-Object {$objects[$_]} | Where-Object {$_ -and $_.Type -eq 'Boolean Toggle' -and $_.Name -eq 'Wrap'})
        $edges = @($sliders | ForEach-Object {(Bounds $_).Right} | Sort-Object -Unique)
        if ($edges.Count -ne 1 -or $toggle.Count -ne 1) { throw "Unexpected Wrap controls: sliders=$($sliders.Count) edges=$($edges.Count) toggles=$($toggle.Count)." }
        ShiftControl $toggle[0] ($edges[0] - (Bounds $toggle[0]).Right) 0
    }
}
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if (Test-Path -LiteralPath $destination) { throw 'Use an unused output path.' }
if (!$archive.WriteToFile($destination,$true,$false)) { throw 'Save failed.' }
$reopened = [GH_IO.Serialization.GH_Archive]::new()
if (!$reopened.ReadFromFile($destination)) { throw 'Reopen failed.' }
if ($reopened.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks.Count -ne $blobs.Count) {
    throw 'Object count changed.'
}
[pscustomobject]@{Path=$destination;Mode=$Mode;Objects=$blobs.Count}
