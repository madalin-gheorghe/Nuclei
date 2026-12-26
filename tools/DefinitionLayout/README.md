# Definition Layout

## Maintain a GH1 and GH2 pair

Use the saved GH1 file as the source when regenerating the GH2 counterpart.
The converter stages a fresh copy, uses the current GH2 adapter, and rejects
reported placeholders. It requires a new output path and leaves the existing
pair untouched.

```powershell
$adapter = Join-Path $env:APPDATA 'McNeel/Rhinoceros/packages/9.0/Nuclei4-GH2/4.2.2'
./tools/DefinitionLayout/Convert-Gh1Definition.ps1 -PluginDirectory $adapter -Path './examples/v4/01_Slime Intro.gh' -OutputPath './output/Slime candidate.ghz'
./tools/DefinitionLayout/Review-Definition.ps1 -Path './output/Slime candidate.ghz' -Reference './examples/v4/01_Slime Intro.gh'
```

For an existing pair, run the second command with the saved GH2 file as
`-Path` and its GH1 companion as `-Reference`. The review uses the GH1 canvas
as a layout reference and checks preservation of the GH2 graph on save and
reopen. Compare settings, inputs, and representative solver output in Rhino
before replacing either companion. There is no automatic GH2-to-GH1 conversion.

The scripts live under `tools/`. Fresh private runs and diagnostics go to the
ignored `development/gh2-validation/scratch/` folder. This workflow does not use any
saved results from `development/gh2-validation/scratch/`.

Point `-PluginDirectory` at the GH2 Yak version installed on the machine when
using the standalone adapter. The isolated launcher verifies that the selected
outer host loaded the embedded adapter. Keep a current local GH1 build available
for the private validation profile.

## Edit a file without opening Rhino

For a whole canvas, generate a JSON manifest and apply it to a new file. The manifest contains absolute top-left `x` and `y` coordinates for each object ID. You can edit those positions in a script or text editor before applying it. `Make-CompactLayout.ps1` supplies a simple starting layout and a labeled SVG overview.

```powershell
$source = 'C:\Nuclei\development\gh2-layouts\scratch\Approved_Definitions\01_Slime Intro.ghz'
& 'C:\Nuclei\tools\DefinitionLayout\Make-CompactLayout.ps1' -Path $source -ManifestPath 'C:\Nuclei\layout.json'
& 'C:\Nuclei\tools\DefinitionLayout\Edit-SliderLayout.ps1' -Path $source -LayoutPath 'C:\Nuclei\layout.json' -OutputPath 'C:\Nuclei\Slime Review.ghz'
```

The archive editor can move every object that stores bounds and a pivot, including components, controls, and GH2 groups. The generated SVG is a schematic of saved rectangles and labels. It does not show native component icons, wires, group styling, or a refreshed Grasshopper canvas. The compact generator scales horizontal positions by 0.92 and can crowd existing groups. Inspect and adjust its manifest before using a review copy in Grasshopper.

GH2 custom values retain their original serialized data types. The earlier slider-width prototype wrote `HostingWidth` as Float32 even though the source stores Float64, which caused the sliders to appear as missing objects. The editor now preserves that type and rejects a mismatch.

`Edit-SliderLayout.ps1` moves an existing top-level number slider in a GH1 `.gh` or GH2 `.ghz` file. It uses the archive DLLs from the Rhino 9 installation in a PowerShell 7.4+ process on Windows. The desktop can stay closed. Use `-RhinoDirectory` for a different install location.

List the sliders, choose the instance ID from that file, then write a new review copy into an existing directory. Positive Y moves down.

```powershell
$tool = 'C:\Nuclei\tools\DefinitionLayout\Edit-SliderLayout.ps1'
$source = 'C:\Nuclei\development\gh2-layouts\scratch\Approved_Definitions\01_Slime Intro.ghz'
& $tool -Path $source -List
$slider = & $tool -Path $source -List | Where-Object Label -eq 'X Voxels'
& $tool -Path $source -ObjectId $slider.Id -DeltaY 8 -OutputPath "$env:TEMP\Slime-layout-review.ghz"
```

### Run the same edit remotely

On an existing Windows worker with PowerShell remoting over SSH, the worker needs the matching archive DLLs and read/write access to the staged files. The client only needs PowerShell and SSH access. This example stages the script and input in a unique worker directory, runs the edit, and downloads the new file. Replace the host, user and client paths with your own.

```powershell
$ErrorActionPreference = 'Stop'
$session = New-PSSession -HostName 'worker.example' -UserName 'designer'
try {
    $job = Invoke-Command -Session $session -ScriptBlock {
        (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))).FullName
    }
    Copy-Item -ToSession $session -LiteralPath $tool -Destination "$job/Edit-SliderLayout.ps1"
    Copy-Item -ToSession $session -LiteralPath $source -Destination "$job/input.ghz"
    Invoke-Command -Session $session -ArgumentList $job -ScriptBlock {
        param($job)
        $edit = "$job/Edit-SliderLayout.ps1"
        $sliders = @(& $edit -Path "$job/input.ghz" -List | Where-Object Label -eq 'X Voxels')
        if ($sliders.Count -ne 1) { throw 'Choose the slider by its instance ID.' }
        & $edit -Path "$job/input.ghz" -ObjectId $sliders[0].Id -DeltaY 8 -OutputPath "$job/review.ghz"
    }
    $download = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
    Copy-Item -FromSession $session -LiteralPath "$job/review.ghz" -Destination $download.FullName
    $download.FullName
} finally { Remove-PSSession $session }
```

For GH1 use `.gh` on both sides and select a slider from the GH1 input. Each output is reopened by its archive library before publication. GH2 checks every other ZIP entry byte for byte. GH1 compares serialized fields and decoded bitmap pixels. GH2's cached canvas thumbnail, undo history, group geometry and opening zoom are carried over from the source. Keep a review copy alongside any relative assets it needs when opened. This pilot covers slider positioning. Native preview rendering, whole-canvas rearrangement and simulation checks use the separate workflow below.

## Review a whole canvas in Rhino

The default batch reviews GH2 examples 10, 11, and 14–18 in one private Rhino session. Vector Fields 1 and 2 are reserved for manual review. The batch reads the current GH2 examples from `examples/v4/gh2/`, pairs each with its GH1 original, and reopens each review copy. The illustrated index goes under `development/gh2-validation/scratch/reviews/Batch_*`. To review selected examples from PowerShell, use `& ./tools/DefinitionLayout/Review-Remaining.ps1 -Numbers 10,11`.

For an installed standalone Yak adapter, pass `-PluginDirectory $adapter`
using the adapter directory from the conversion example above.

Double-click **Review Definition.cmd**, choose a saved Grasshopper file, and wait for the output folder to open. Open **Review.html** to inspect the canvas or open the definition itself in Rhino. Each run creates a dated folder under **Layout Reviews** beside the chosen file.

The tool runs locally with the Nuclei repository, Rhino 9 for Windows, both Grasshopper editors and the installed Nuclei adapter. It accepts GH1 `.gh` or `.ghx` and GH2 `.ghz`. A copy keeps its input format.

It uses the graph's ordered connections and native port positions to place controls and components. It packs related groups together, expands value lists, normalizes sliders, groups preview outputs and fits the opening view. For a converted Nuclei example it looks for the matching GH1 filename under `examples/v4`. Controls at corresponding positions identify reference group colours. GH2 solvers with an empty Run input receive a toggle set to false. GH1 solvers with a timer retain their timer.

The copy is reopened before the result folder is published. Checks cover component identities, ordered connections, slider limits and values, toggle states, list selections, preview flags and the opening frame. GH1 edits use the original archive as the base for presentation changes. GH2 checks object payloads and embedded assets across the save. Read **review.json** for significant moves, removed groups and intersections that need a visual check. Inspect wire crossings and the overview before approving a definition. Simulations stay paused during layout. For files that load assets from relative paths, check those links from the new review folder.

GH1 review copies save components in icon view. The tool uses shorter horizontal gaps between controls and components, keeps ordered groups in their original branch rows where practical, and centres a timer beneath its target solver.

The Preview group contains every dedicated preview component, including hidden or disconnected ones, and controls used only by those components. The tool checks group membership and visibility separately after reopening.

For command-line use:

```powershell
& 'C:\Nuclei\tools\DefinitionLayout\Review-Definition.ps1' -Path 'C:\Nuclei\development\gh2-layouts\scratch\Current_Definitions\08_City Map.ghz'
```

Use `-Reference` to select a differently named GH1 original, `-OutputDirectory` to choose another parent folder, or `-PluginDirectory` for another Nuclei adapter installation. An error stops publication and reports its diagnostic folder.

To refine solver and preview wires across examples 10–18, pass the previous review folder to `Review-Remaining.ps1 -FromBatch`. One Rhino session reopens all nine review copies. The new batch's `Review.html` includes the measured horizontal wire counts and a close-up of each solver and its previews.
