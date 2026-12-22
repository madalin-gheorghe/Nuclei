# Volume preview build notes

[Restore-Preview.ps1](Restore-Preview.ps1) reconstructs the integrated GH1 preview from the simulation source and the changes here. This preserves the earlier test baseline and avoids keeping two copies of the entire plug-in.

- **component/** supplies the preview project and four GH1 changes. The restore script combines them with the common component sources and icons. The Volume display menu selects Auto, Opaque or Translucent on an eligible 3D field.
- **renderer/** contains the complete Direct3D 11 preview project. Auto selects opaque D5 Studio in Shaded, Arctic and Rendered. Wireframe and Ghosted use the translucent path on eligible fields.
- **shaders/** holds the extra shader inputs. The opaque viewport pass uses [its own field constants](shaders/viewport/field.hlsl). Replacing these with the baseline field breaks the depth calculation. The preview-only floor receiver is distinct from the depth-tested receiver used when Rhino objects are present.
- **verify/** compiles nine additional passes and checks each digest. Eighteen more renderer shaders come from the baseline build. The [renderer manifest](renderer-shaders.sha256) lists 27 inputs. The [GH1 manifest](component-resources.sha256) lists 52 shaders and one resource file.

## Rebuild prerequisites

Use Windows, PowerShell 7, .NET SDK 8.0.418 or a compatible patch, and the .NET 7 Windows targeting pack. The preview project files reference the default NuGet cache under the user profile, including Grasshopper and RhinoCommon 8.0.23304.9001. Use Rhino 9 for runtime tests. The baseline restore also resolves Vortice.D3DCompiler 2.4.1-beta. A first build compiles shaders and can take several minutes.

Run the [top-level build command](../README.md) from the repository root. With a matching Release build already present, use `-UseExistingBase` to skip recompiling the baseline. For an offline build with populated package caches, supply `-RestoreSource` followed by the path to a local NuGet source.

Inside the unique output folder, inspect `renderer/bin/Release/net7.0-windows` and `component/bin/Release/net7.0-windows`. The script makes no changes to Rhino, Grasshopper library folders or package registrations. A successful build establishes resource parity. Rebuilt assemblies can have different full file hashes. Verify runtime behavior separately.

## Preview checks before distribution

Check Auto and both explicit modes on the same eligible volume. Compare close and distant views in Shaded, Arctic and Rendered. Orbit with an empty Rhino scene and then with modeled geometry to exercise both floor receivers. Measure redraw intervals on the final installed payload and record the viewport size, device and driver. Repeat normal document opening in a clean process and inside a running Grasshopper editor. Keep both startup routes identifiable.
