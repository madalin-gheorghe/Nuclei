#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$OutputPath,
    [Parameter(Mandatory)][string]$LayoutPath,
    [int]$TargetTrackWidth = 120,
    [Nullable[int]]$RightEdge,
    [Nullable[int]]$OriginalRightEdge,
    [string[]]$Names,
    [string]$RhinoDirectory = 'C:\Program Files\Rhino 9'
)
$ErrorActionPreference = 'Stop'
[Reflection.Assembly]::LoadFrom((Join-Path $RhinoDirectory 'System/netcore/RhinoCommon.dll')) | Out-Null
Add-Type -Path (Join-Path $RhinoDirectory 'Plug-ins/Grasshopper/GH_IO.dll')
[Reflection.Assembly]::LoadFrom((Join-Path $RhinoDirectory 'Plug-ins/Grasshopper/Grasshopper.dll')) | Out-Null
$archive = [GH_IO.Serialization.GH_Archive]::new()
if (!$archive.ReadFromFile((Get-Item -LiteralPath $Path).FullName)) { throw 'Cannot read GH1 file.' }
$changes = @()
foreach ($blob in $archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionObjects').Chunks) {
    if ($blob.GetString('Name') -ne 'Number Slider') { continue }
    $chunk = $blob.FindChunk('Container')
    $name = $chunk.GetString('NickName')
    if ($Names -and $name -notin $Names) { continue }
    $slider = [Grasshopper.Kernel.Special.GH_NumberSlider]::new()
    $slider.CreateAttributes()
    if (!$slider.Read($chunk)) { throw "Cannot load slider $name" }
    $slider.Attributes.PerformLayout()
    $bounds = $slider.Attributes.Bounds
    if ($null -ne $OriginalRightEdge -and [math]::Abs($bounds.Right - $OriginalRightEdge.Value) -gt 0.1) { continue }
    $nameWidth = $bounds.Width - $slider.Slider.Bounds.Width
    if ($nameWidth -lt 20 -or $nameWidth -gt 300) { throw "Unexpected label width for $name : $nameWidth" }
    $width = $nameWidth + $TargetTrackWidth
    $changes += [ordered]@{
        id = $chunk.GetGuid('InstanceGuid').ToString()
        x = $(if ($null -ne $RightEdge) { $RightEdge.Value - $width } else { $bounds.Right - $width })
        y = [float]$bounds.Y
        width = $width
    }
}
if (!$changes.Count) { throw 'No sliders matched.' }
$changes | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $LayoutPath
& (Join-Path $PSScriptRoot 'Edit-SliderLayout.ps1') -Path $Path -LayoutPath $LayoutPath -OutputPath $OutputPath
