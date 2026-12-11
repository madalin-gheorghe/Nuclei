#requires -Version 7.4
[CmdletBinding(DefaultParameterSetName='List')]
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(ParameterSetName='List')][switch]$List,
    [Parameter(Mandatory,ParameterSetName='Move')][guid]$ObjectId,
    [Parameter(Mandatory,ParameterSetName='Layout')][string]$LayoutPath,
    [Parameter(ParameterSetName='Move')][int]$DeltaX,
    [Parameter(ParameterSetName='Move')][int]$DeltaY,
    [Parameter(Mandatory,ParameterSetName='Move')]
    [Parameter(Mandatory,ParameterSetName='Layout')][string]$OutputPath,
    [string]$RhinoDirectory = 'C:\Program Files\Rhino 9'
)
$ErrorActionPreference = 'Stop'
$source = (Get-Item -LiteralPath $Path).FullName
$extension = [IO.Path]::GetExtension($source).ToLowerInvariant()
$editing = $PSCmdlet.ParameterSetName -ne 'List'
if ($editing) {
    if ($PSCmdlet.ParameterSetName -eq 'Move' -and !$DeltaX -and !$DeltaY) { throw 'Specify a nonzero offset in canvas units.' }
    $destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
    if ([IO.Path]::GetExtension($destination) -ne $extension -or (Test-Path -LiteralPath $destination)) {
        throw 'Use an unused output filename with the same extension as the input.'
    }
    $temp = Join-Path ([IO.Path]::GetDirectoryName($destination)) (([guid]::NewGuid()).ToString() + $extension)
}
if ($PSCmdlet.ParameterSetName -eq 'Layout') {
    $changes = @(Get-Content -LiteralPath $LayoutPath -Raw | ConvertFrom-Json)
    if (!$changes.Count) { throw 'Layout file is empty.' }
    $ids = @($changes | ForEach-Object {[guid]$_.id})
    if (@($ids | Select-Object -Unique).Count -ne $ids.Count) { throw 'Duplicate object IDs.' }
}

function Read-Gh1($file) {
    $archive = [GH_IO.Serialization.GH_Archive]::new()
    if (!$archive.ReadFromFile($file)) { throw "Cannot read $file" }
    return $archive
}

function Read-Gh2Root($zip) {
    $stream = $zip.GetEntry('Document.root').Open()
    try { return [GrasshopperIO.IO]::ReadNodeFromStream($stream,$null) } finally { $stream.Dispose() }
}

function Get-Gh1Content($archive) {
    # GH_IO re-encodes bitmap containers on write. Compare their dimensions
    # and decoded pixels, and compare the other serialized fields verbatim.
    [xml]$xml = $archive.Serialize_Xml()
    foreach ($node in $xml.SelectNodes('//bitmap')) {
        $stream = [IO.MemoryStream]::new([Convert]::FromBase64String($node.InnerText))
        try {
            $bitmap = [Drawing.Bitmap]::new($stream)
            try {
                $rect = [Drawing.Rectangle]::new(0,0,$bitmap.Width,$bitmap.Height)
                $bits = $bitmap.LockBits($rect,'ReadOnly','Format32bppArgb')
                try {
                    $pixels = [byte[]]::new(4*$bitmap.Width*$bitmap.Height)
                    for ($y=0; $y -lt $bitmap.Height; $y++) {
                        [Runtime.InteropServices.Marshal]::Copy([IntPtr]::Add($bits.Scan0,$y*$bits.Stride),$pixels,$y*4*$bitmap.Width,4*$bitmap.Width)
                    }
                    $node.SetAttribute('length',"$($bitmap.Width)x$($bitmap.Height)")
                    $node.InnerText = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($pixels))
                } finally { $bitmap.UnlockBits($bits) }
            } finally { $bitmap.Dispose() }
        } finally { $stream.Dispose() }
    }
    return ,([Text.Encoding]::UTF8.GetBytes($xml.DocumentElement.OuterXml))
}

function Get-AssetHashes($zip) {
    $map = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName -ceq 'Document.root') { continue }
        $stream = $entry.Open()
        try { $map.Add($entry.FullName, [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))) }
        finally { $stream.Dispose() }
    }
    return $map
}

try {
    switch ($extension) {
        '.gh' {
            Add-Type -Path (Join-Path $RhinoDirectory 'Plug-ins/Grasshopper/GH_IO.dll')
            $archive = Read-Gh1 $source
            $objects = $archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects')
            $sliders = @(foreach ($blob in $objects.Chunks) {
                $obj = $blob.FindChunk('Container')
                if (!$obj) { continue }
                if ($PSCmdlet.ParameterSetName -ne 'Layout' -and $blob.GetGuid('GUID') -ne [guid]'57da07bd-ecab-415d-9d86-af36d7073abc') { continue }
                [pscustomobject]@{Id=$obj.GetGuid('InstanceGuid'); Label=$obj.GetString('NickName'); Node=$obj.FindChunk('Attributes'); Container=$obj}
            })
        }
        '.ghz' {
            Add-Type -Path (Join-Path $RhinoDirectory 'Plug-ins/Grasshopper2/net8.0/GrasshopperIO.dll')
            $zip = [IO.Compression.ZipFile]::OpenRead($source)
            try {
                $root = Read-Gh2Root $zip
                if ($editing) { $assets = Get-AssetHashes $zip }
            } finally { $zip.Dispose() }
            $sliders = @(foreach ($blob in $root.FindNode('Objects').Nodes) {
                if ($PSCmdlet.ParameterSetName -ne 'Layout' -and $blob.FindItem('name').RawData -cne 'Grasshopper2.Parameters.Special.NumberSliderObject') { continue }
                $obj = $blob.FindNode('obj')
                [pscustomobject]@{Id=[guid]$obj.FindItem('id').RawData; Label=$obj.FindItem('UserName').RawData; Node=$obj.FindNode('CustomValues')}
            })
        }
        default { throw 'Supported formats are .gh and .ghz.' }
    }
    if (!$editing) { $sliders | Select-Object Id,Label; return }
    if ($PSCmdlet.ParameterSetName -eq 'Layout') {
        $selected = @($changes | ForEach-Object {
            $change = $_
            $matches = @($sliders | Where-Object Id -eq ([guid]$change.id))
            if ($matches.Count -ne 1) { throw "Unknown object ID $($change.id)." }
            if ($null -eq $change.x -or $null -eq $change.y) { throw "Missing x or y for $($change.id)." }
            [pscustomobject]@{Object=$matches[0]; X=[float]$change.x; Y=[float]$change.y; Width=$change.width; HostingWidth=$change.hostingWidth; Label=$change.label}
        })
    } else {
        $matches = @($sliders | Where-Object Id -eq $ObjectId)
        if ($matches.Count -ne 1) { throw "Expected one number slider with instance ID $ObjectId." }
        $selected = @([pscustomobject]@{Object=$matches[0]; X=$null; Y=$null; Width=$null; HostingWidth=$null; Label=$null})
    }
    if ($extension -eq '.gh') {
        foreach ($edit in $selected) {
            $node=$edit.Object.Node
            if (!$node -or !$node.ItemExists('Bounds')) {
                throw "Object $($edit.Object.Id) has no saved canvas bounds."
            }
            $bounds = $node.GetDrawingRectangleF('Bounds')
            $hasPivot = $node.ItemExists('Pivot')
            if ($hasPivot) { $pivot = $node.GetDrawingPointF('Pivot') }
            $dx=if($null -eq $edit.X){$DeltaX}else{$edit.X-$bounds.X}
            $dy=if($null -eq $edit.Y){$DeltaY}else{$edit.Y-$bounds.Y}
            $bounds.Offset([float]$dx,[float]$dy)
            if($null -ne $edit.Width){$bounds.Width=[float]$edit.Width}
            if ($hasPivot) { $pivot.X += $dx; $pivot.Y += $dy }
            $null = $node.RemoveItem('Bounds')
            if ($hasPivot) { $null = $node.RemoveItem('Pivot') }
            $node.SetDrawingRectangleF('Bounds',$bounds)
            if ($hasPivot) { $node.SetDrawingPointF('Pivot',$pivot) }
            if($null -ne $edit.Label){
                $null=$edit.Object.Container.RemoveItem('NickName')
                $edit.Object.Container.SetString('NickName',[string]$edit.Label)
            }
        }
        $expected = Get-Gh1Content $archive
        if (!$archive.WriteToFile($temp,$true,$false)) { throw 'GH1 write failed.' }
        $actual = Get-Gh1Content (Read-Gh1 $temp)
    } else {
        foreach ($edit in $selected) {
          $node=$edit.Object.Node
          $changed = @()
          $boundsIndex=0..([int]$node.FindItem('Count').RawData - 1) | Where-Object {$node.FindItem([GrasshopperIO.Name]::new('Key',$_)).RawData -ceq 'Attr.Bounds'} | Select-Object -First 1
          if ($null -eq $boundsIndex) { throw "Object $($edit.Object.Id) has no bounds." }
          $old=$node.FindItem([GrasshopperIO.Name]::new('Val',$boundsIndex)).RawData
          $dx=if($null -eq $edit.X){$DeltaX}else{$edit.X-$old[0]}
          $dy=if($null -eq $edit.Y){$DeltaY}else{$edit.Y-$old[1]}
          foreach ($i in 0..([int]$node.FindItem('Count').RawData - 1)) {
            $key = $node.FindItem([GrasshopperIO.Name]::new('Key',$i)).RawData
            if ($key -cnotin 'Attr.Bounds','Attr.Pivot') { continue }
            $item = [GrasshopperIO.Name]::new('Val',$i)
            $xy = $node.FindItem($item).RawData.Clone()
            if ($xy -isnot [single[]] -or $xy.Length -ne @{ 'Attr.Bounds'=4; 'Attr.Pivot'=2 }[$key]) { throw "Unknown geometry for $key" }
            $xy[0] += $dx
            $xy[1] += $dy
            if($key -ceq 'Attr.Bounds' -and $null -ne $edit.Width){$xy[2]=[single]$edit.Width}
            $value = [GrasshopperIO.DataBase.Value]::op_Implicit([single[]]$xy)
            $node.ReplaceItem([GrasshopperIO.DataBase.Item]::new($item,$value))
            $changed += $key
        }
          if (($changed | Sort-Object) -join ',' -cne 'Attr.Bounds,Attr.Pivot') { throw "Incomplete geometry for $($edit.Object.Id)." }
          if($null -ne $edit.HostingWidth){
            for($i=0;$i -lt [int]$node.FindItem('Count').RawData;$i++){
              if($node.FindItem([GrasshopperIO.Name]::new('Key',$i)).RawData -ceq 'HostingWidth'){
                $item=[GrasshopperIO.Name]::new('Val',$i)
                $originalType=$node.FindItem($item).Type
                $node.ReplaceItem([GrasshopperIO.DataBase.Item]::new($item,[GrasshopperIO.DataBase.Value]::op_Implicit([double]$edit.HostingWidth)))
                if($node.FindItem($item).Type -ne $originalType){throw 'HostingWidth data type changed.'}
              }
            }
          }
        }
        $expected = [GrasshopperIO.IO]::WriteNodeToByteArray($root,$null)
        [IO.File]::Copy($source,$temp)
        $zip = [IO.Compression.ZipFile]::Open($temp,[IO.Compression.ZipArchiveMode]::Update)
        try {
            $zip.GetEntry('Document.root').Delete()
            $stream = $zip.CreateEntry('Document.root').Open()
            try { $stream.Write($expected,0,$expected.Length) } finally { $stream.Dispose() }
        } finally { $zip.Dispose() }
        $zip = [IO.Compression.ZipFile]::OpenRead($temp)
        try {
            $actual = [GrasshopperIO.IO]::WriteNodeToByteArray((Read-Gh2Root $zip),$null)
            $saved = Get-AssetHashes $zip
            if ($saved.Count -ne $assets.Count) { throw 'Archive entry count changed.' }
            foreach ($key in $assets.Keys) { if ($saved[$key] -ne $assets[$key]) { throw "Entry changed: $key" } }
        } finally { $zip.Dispose() }
    }
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($actual)) -ne
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($expected))) { throw 'Reopened document differs from the intended edit.' }
    [IO.File]::Move($temp,$destination)
    [pscustomobject]@{Path=$destination; Moved=$selected.Count}
} finally {
    if ($editing -and $temp -and [IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
}
