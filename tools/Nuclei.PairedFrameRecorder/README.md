# Paired trails / volume recorder for 14_3D Intro.gh

C# Script source for **Grasshopper 1 in Rhino 9 on Windows**, with Nuclei V4 loaded.
Uses the solver and preview instance IDs in `examples/v4/14_3D Intro.gh`.
The separate `14_3D Intro_PairedCapture.gh` here is an unchanged copy of the
original, ready for adding the C# component below. The recorder is supplied as
source; it is **not embedded** in this copy. The original definition is untouched.

## Set up

1. Open **`14_3D Intro_PairedCapture.gh` from this folder**, and work only in this
   separate copy. Pause its Trigger. Reset once with True, then set Reset
   to False. You may run the simulation to a desired starting state, then pause it.
2. Set the desired camera, background and volume/trail appearance. Use a model
   viewport and Grasshopper's normal full preview, with selected-only preview off.
   Keep other Rhino geometry hidden if you do not want it in the captures.
3. Add a **C# Script** component in **SDK mode**. Create these inputs, in order,
   all with **Item** access and these type hints:

   | Input | Type hint | Example |
   | --- | --- | --- |
   | Run | bool | Boolean Toggle initially False |
   | Folder | string | `C:\Nuclei\output\3d-intro` in a text Panel |
   | Pairs | int | 300 |
   | Width | int | 1920 |
   | Height | int | 1080 |

4. Rename the data output `a` to **Status** and add a second data output named
   **Progress**, after Status (leave the special `out` output alone).
   Paste the **entire** `PairedFrameRecorder.cs` into the editor, replacing the
   default script. Do not wire the recorder to the solver or its outputs.
5. Toggle Run to True. Progress appears on the component and the numeric
   **Progress** output; connect a Panel to read it. The output folder is
   printed in Rhino's command history. Toggle Run to False or press Escape to stop.
   Before another recording, set Run to False and back to True.

The recorder continues from the current state; its first pair is the **next**
simulation iteration. Ensure Max Iterations allows at least Pairs more steps.
Progress is a number equal to `completed pairs / Pairs`: with Pairs = 5 it goes
`0 → 0.20 → 0.40 → 0.60 → 0.80 → 1.00`. It updates after both images of a pair
are saved. Stopping early retains the completed fraction; starting a new run
resets it to 0. Refreshing this output does not expire the simulation solver.
Do not edit simulation inputs, change documents, recompile the recorder or enable
Triggers during recording. Turn Run off before editing/removing the script.

## Output

Each recording creates a new `paired-<timestamp>-<id>` folder:

```text
trails/frame_000001.png  trails, iteration N+1
volume/frame_000001.png  volume, iteration N+1
trails/frame_000002.png  trails, iteration N+2
volume/frame_000002.png  volume, iteration N+2
pairs.csv               pair / iteration / both filenames
```

Matching filenames in the two folders represent the same simulation iteration.
The CSV stores both paths relative to the recording folder. Both captures use the
same camera snapshot for their pair and the same resolution. A completed pair is logged
only after both captures succeed. Unfinished temporary images are discarded.
Other GH previews are hidden during recording, then restored. All GH Triggers in
this document are paused and **stay paused** when recording ends; re-enable the
desired Trigger manually to continue simulating. The recorder never changes Reset.

The UI timer runs step -> trails capture -> volume capture on the Rhino UI thread.
Both previews are visible during the simulation step so Nuclei prepares both GPU
outputs. Showing a previously hidden preview requires a preview-only solve to
re-register its display conduit. These solves do not expire the solver. Iteration
checks abort if any solve unexpectedly advances the simulation between captures.

For camera animation, use `../Nuclei.CameraControl/OrbitCamera.cs` and its setup
README. Connect this component's Progress output to the orbit component's Progress
input and keep its Apply toggle True. Before each simulation step, the recorder
publishes current Progress and solves the downstream camera. After the step it
snapshots the view once for both captures. Keep the same Rhino viewport active;
do not connect Progress back to simulation settings. Camera motion can occur
between pairs, while each pair still uses one identical saved camera.

Import `trails/frame_%06d.png` and `volume/frame_%06d.png` as separate image
sequences. They stay synchronized by matching frame number. 300 pairs produce
300 frames per sequence, or 10 seconds each at 30 fps.

## Verification

The source is checked against the installed Rhino 9 / GH1 APIs with a compile-only
shim for the script host's injected `GH_ScriptInstance` base. Archive IDs and V4
runtime type names are checked against the actual example and owning source.
The copy was verified byte-for-byte against the original. Live GPU capture in
Rhino remains to be verified: start with **Pairs = 2** and
check that each folder contains its intended preview, matching frame numbers show
the same simulation state, and each CSV row points to both files at one iteration.
