#requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Path,
      [Parameter(Mandatory)][string]$OutputPath,
      [switch]$Growth1Spacing)
$ErrorActionPreference = 'Stop'
$rhino = 'C:\Program Files\Rhino 9'
[Reflection.Assembly]::LoadFrom((Join-Path $rhino 'System/netcore/RhinoCommon.dll')) | Out-Null
[Reflection.Assembly]::LoadFrom((Join-Path $rhino 'Plug-ins/Grasshopper/Grasshopper.dll')) | Out-Null
Add-Type -Path (Join-Path $rhino 'Plug-ins/Grasshopper/GH_IO.dll')
$assembly = [Reflection.Assembly]::LoadFrom('C:\Users\madal\AppData\Roaming\Grasshopper\Libraries\Nuclei4.gha')
$solver = [Activator]::CreateInstance($assembly.GetType('Nuclei4.SolverGPU'))
$archive = [GH_IO.Serialization.GH_Archive]::new()
if (!$archive.ReadFromFile((Get-Item -LiteralPath $Path).FullName)) { throw 'Cannot read GH1 review.' }
$blobs = $archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks
$solverBlob = @($blobs | Where-Object { $_.GetGuid('GUID') -eq $solver.ComponentGuid })
if ($solverBlob.Count -ne 1) { throw 'Expected one GH1 solver.' }
$container = $solverBlob[0].FindChunk('Container')
$savedOutputs = @($container.Chunks | Where-Object Name -eq 'param_output').Count
if ($savedOutputs -eq 2) {
    $chunk = $container.CreateChunk('param_output', 2)
    if (!$solver.Params.Output[2].Write($chunk)) { throw 'Cannot write GPU Status output.' }
} elseif ($savedOutputs -ne 3) { throw "Unexpected solver output count: $savedOutputs" }

if ($Growth1Spacing) {
    $move = @{
        'd97afa39-cdb1-42c3-ab80-94d17cec2479' = 24 # Minimum Neighbours
        '11a0a407-9161-4606-8301-888f2b64f6b6' = 24 # Maximum Neighbours
        'c2521390-5f6d-44a2-9af1-ba1ea9f39b17' = 24 # Frequency
    }
    foreach ($blob in $blobs) {
        $obj = $blob.FindChunk('Container')
        if (!$obj) { continue }
        $id = $obj.GetGuid('InstanceGuid').ToString()
        if (!$move.ContainsKey($id) -and $id -ne 'c4cd18a0-a134-47ad-b328-c0eebccc188b') { continue }
        $attributes = $obj.FindChunk('Attributes')
        $bounds = $attributes.GetDrawingRectangleF('Bounds')
        if ($id -eq 'c4cd18a0-a134-47ad-b328-c0eebccc188b') {
            $bounds.X -= 29 # Align Divide toggle with slider right edges.
        } else {
            $bounds.Y += $move[$id]
        }
        $null = $attributes.RemoveItem('Bounds')
        $attributes.SetDrawingRectangleF('Bounds', $bounds)
        if ($attributes.ItemExists('Pivot')) {
            $pivot = $attributes.GetDrawingPointF('Pivot')
            $pivot.Y += $move[$id]
            $null = $attributes.RemoveItem('Pivot')
            $attributes.SetDrawingPointF('Pivot', $pivot)
        }
    }
}
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if (Test-Path -LiteralPath $destination) { throw 'Use an unused output path.' }
if (!$archive.WriteToFile($destination, $true, $false)) { throw 'GH1 save failed.' }
$reopened = [GH_IO.Serialization.GH_Archive]::new()
if (!$reopened.ReadFromFile($destination)) { throw 'Reopen failed.' }
$savedSolver = @($reopened.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks |
    Where-Object { $_.GetGuid('GUID') -eq $solver.ComponentGuid })[0]
$fresh = [Activator]::CreateInstance($assembly.GetType('Nuclei4.SolverGPU'))
if (!$fresh.Read($savedSolver.FindChunk('Container')) -or $reopened.Messages.Count) {
    throw 'Reopened solver generated an archive warning.'
}
[pscustomobject]@{Path=$destination;SolverOutputs=$fresh.Params.Output.Count;Growth1Spacing=[bool]$Growth1Spacing}
