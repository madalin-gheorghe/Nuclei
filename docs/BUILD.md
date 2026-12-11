# Build Nuclei on Windows

Run the commands below from the repository root in PowerShell. Use the .NET
SDK selected by [global.json](../global.json), currently 8.0.418 with patch
roll-forward. Run `dotnet --version` from the root to confirm the selection.
Starting from the root also avoids picking up a local SDK override inside a
project directory.
Restore needs NuGet access or a local source containing the same packages.
Visual Studio is optional.

| Project | Host for runtime testing | Build targets |
| --- | --- | --- |
| V3 GH1 | Rhino 8 or 9, Grasshopper 1 | `net48`, `net7.0-windows` |
| V4 GH1 | Rhino 9 on Windows, Grasshopper 1 | `net48`, `net7.0-windows` |
| V4 GH2 adapter | Rhino 9 on Windows with Grasshopper 2 | `net8.0-windows`, Grasshopper2 SDK `9.0.26300.9401` |

```powershell
dotnet build src/v3/Nuclei3/Nuclei3.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true
dotnet build src/v4/Nuclei4/Nuclei4.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true
dotnet build src/v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true -p:BuildYakPackage=false
```

These commands produce build outputs under each project's `bin/Release`.
The V4 shader compiler uses Windows Direct3D and a first build can take several
minutes. GH2 also runs the approved icon and runtime bundle checks. The GH1
projects resolve RhinoCommon and Grasshopper from the NuGet `8.0.*` package
series. The V3 Yak staging script pins its own release SDK package version.

## Local Rhino 9 V4 plugin paths

| Plugin | Build output (from `C:\Nuclei`) | Directory Rhino loads from |
| --- | --- | --- |
| GH1, modern .NET | `src\v4\Nuclei4\bin\Release\net7.0-windows\Nuclei4.gha` | `%APPDATA%\Grasshopper\Libraries\Nuclei4\` |
| GH2 | `src\v4\Nuclei4.GH2\bin\Release\net8.0-windows\Nuclei4.GH2.rhp` | `%USERPROFILE%\AppData\Local\Nuclei\Grasshopper2\` |

The GH1 directory also contains its `Nuclei4.*.dll`, Vortice, SharpGen, and
`.deps.json` dependencies. The GH2 directory contains `Nuclei4.dll`, the shared
runtime DLLs, and `Nuclei4.GH2.deps.json`. GH2 loads the `.rhp` path listed in
`%APPDATA%\Grasshopper2\Settings\CustomPluginInclude.txt`; this file currently
points to the directory above. Restart Rhino after replacing loaded plugins.

## Installed Rhino paths

The production builds above obtain SDK references from NuGet. Host-bound
probes, Rhino debug launches, icon authoring, and packaging use files from
Rhino installations. Windows discovery uses `Program Files\Rhino 8` or
`Program Files\Rhino 9` and falls back to `Rhino 9 WIP` when the standard
Rhino 9 executable is absent.

Set either variable to override discovery. Use installation roots containing
`System\Rhino.exe`.

```powershell
$env:NUCLEI_RHINO8_ROOT = 'D:\Applications\Rhino 8'
$env:NUCLEI_RHINO9_ROOT = 'D:\Applications\Rhino 9'
```

For an individual project invocation, `-p:Rhino8Root=...` or
`-p:Rhino9Root=...` takes precedence. Validators also accept an explicit
`-RhinoExe` and `-GrasshopperDll`. When only the executable is supplied, the
validator looks for Grasshopper alongside that Rhino installation.
Set `NUCLEI_RHINO9_ROOT` before starting VS Code when using the checked-in
GH2 launch profiles on Windows, so the debugger inherits the variable.

Local packaging is a separate step. V3 accepts `-YakPath` and GH2 accepts
`-p:YakExecutable=...` if Yak resides outside the selected Rhino root.
The legacy install verifier requires `ilspycmd` on PATH or an explicit
`-IlspyPath`.
