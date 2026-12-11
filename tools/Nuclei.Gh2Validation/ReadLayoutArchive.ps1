param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$OutputPath)
$ErrorActionPreference='Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper2\net8.0\GrasshopperIO.dll'
function DescribeNode($node){
 @{name=$node.Name.ToString();items=@($node.Items | ForEach-Object {@{name=$_.Name.ToString();type=$_.Value.Type.ToString();value=$_.Value.RawData}});nodes=@($node.Nodes | ForEach-Object {DescribeNode $_})}
}
$archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Path))
try{
 $stream=$archive.GetEntry('Document.root').Open()
 try{$root=[GrasshopperIO.IO]::ReadNodeFromStream($stream,$null)}finally{$stream.Dispose()}
 DescribeNode $root | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $OutputPath -Encoding utf8
}finally{$archive.Dispose()}
