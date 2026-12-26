param([string]$Output = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\interfaces-20261202\solver-archive-inventory.json'))))
$ErrorActionPreference = 'Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper2\net8.0\GrasshopperIO.dll'
function DescribeNode($node) {
    if ($null -eq $node) { return $null }
    @{ name = $node.Name.ToString(); items = @($node.Items | ForEach-Object {
        @{name=$_.Name.ToString(); type=$_.Value.Type.ToString(); value=$_.Value.RawData}
    }); nodes = @($node.Nodes | ForEach-Object { DescribeNode $_ }) }
}
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$paths = @(& rg --files --hidden --no-ignore $repo -g '*.ghz' -g '*.ghautosave' -g '!**/baseline/**' -g '!**/bin/**' -g '!**/obj/**')
$rows = @(); $errors = @()
foreach ($path in $paths) {
    $zip = $null
    try {
        $zip = [IO.Compression.ZipFile]::OpenRead($path)
        $entry = $zip.GetEntry('Document.root'); if (!$entry) { continue }
        $stream = $entry.Open()
        try { $root = [GrasshopperIO.IO]::ReadNodeFromStream($stream, $null) } finally { $stream.Dispose() }
        $objects = $root.FindNode([GrasshopperIO.Name]::new('Objects'))
        foreach ($blob in $objects.Nodes) {
            $obj = $blob.FindNode([GrasshopperIO.Name]::new('obj'))
            if (!$obj) { continue }
            $parameters = $obj.FindNode([GrasshopperIO.Name]::new('Parameters'))
            if (!$parameters) { continue }
            $inputs = $parameters.FindNode([GrasshopperIO.Name]::new('in'))
            $outputs = $parameters.FindNode([GrasshopperIO.Name]::new('out'))
            # The old solver is the only Nuclei component with this exact signature.
            $names = @($inputs.Nodes | ForEach-Object { ($_.FindNode([GrasshopperIO.Name]::new('Nomen'))).Items | ForEach-Object {$_.Value.RawData} })
            if ($inputs.NodeCount -ne 8 -or $outputs.NodeCount -ne 4 -or 'Step' -notin $names) { continue }
            $rows += @{path=$path; sha256=(Get-FileHash -LiteralPath $path).Hash; blob=DescribeNode $blob}
        }
    } catch { $errors += @{path=$path; reason=$_.Exception.Message} }
    finally { if ($zip) {$zip.Dispose()} }
}
@{files=$paths.Count; solvers=$rows; errors=$errors} | ConvertTo-Json -Depth 65 | Set-Content -LiteralPath $Output -Encoding utf8
Write-Output "Inventoried $($paths.Count) files, $($rows.Count) old solvers, $($errors.Count) read errors: $Output"
