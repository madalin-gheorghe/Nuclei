# Set the Rhino camera from GH1

Add a C# Script component in **SDK mode** and paste the entire `SetCamera.cs` file.
Create these inputs in order, all with **Item** access:

| Input | Type hint | Example |
| --- | --- | --- |
| Apply | bool | Button |
| Position | Point3d | Construct Point: (400, -400, 300) |
| Target | Point3d | Construct Point: (125, 125, 125) |
| FOV | double | Slider: 45 |

Rename the data output `a` to `Status`; keep the special `out` output.
Click the desired Rhino **model viewport**, then press Apply in Grasshopper.
The script switches it to perspective and sets its position, target and FOV.
FOV is the **full vertical angle in degrees**, between 0 and 179, exclusive.
The example coordinates are a starting point for the 250³ example; adjust to fit.

The camera stays upright relative to world Z; when looking along Z, world Y is up.
A True toggle instead of a Button reapplies the camera whenever this component
solves. A Button is preferable when preparing a fixed view for recording.

For a fixed recording camera, apply the camera **before** toggling the recorder's
Run input to True. The recorder snapshots the current view before each pair and
keeps it fixed across the trails and volume captures. Neither script changes a
GH definition on disk.

## Animate a full orbit with Progress

Use the updated paired recorder source and a separate C# component containing
**`OrbitCamera.cs`**. Keep the existing fixed-camera component's Apply off.
The orbit component needs these Item inputs, in order:

| Input | Type hint | Value |
| --- | --- | --- |
| Apply | bool | Toggle True |
| Progress | double | Wire from recorder's Progress output |
| Position | Point3d | (457.6949301751341, 125, 91.78785429016611) |
| Target | Point3d | (125, 125, 125) |
| FOV | double | 25 |

Output: **Status**. Keep the supplied starting Position constant; do not feed a
moving camera position back into it. Activate the desired Rhino model viewport,
enable the orbit component, then start the recorder. Keep that viewport active.

The camera circles the target about world Z, counterclockwise as seen from above,
keeping its initial height and horizontal radius. Target and 25° vertical FOV stay
fixed. The recorder publishes Progress and solves the camera before each pair,
then freezes that camera for both images. Do not wire Progress to solver inputs.

For N pairs, recorded angles are `0, 360/N, ..., 360*(N-1)/N` degrees. At completion,
Progress reaches 1 and the viewport returns to 360° (the starting view). That last
duplicate endpoint is not captured, so the sequence loops without an extra held
frame. Example: 5 pairs capture 0°, 72°, 144°, 216°, 288°.

Compiled against installed Rhino 9/GH1 APIs using a compile-only script-host shim.
Live viewport application and animated recording have not been tested.
