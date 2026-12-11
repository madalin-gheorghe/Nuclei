# Rebuild and install standalone Nuclei 4 for Rhino 9 Windows

This guide is for agents updating the two direct-download files. The deliverables are **one file per editor**: `Nuclei4.gha` for Grasshopper 1 (GH1) and `Nuclei4.GH2.rhp` for Grasshopper 2 (GH2). Build them for Rhino 9 modern .NET on Windows. The ordinary builds and Yak package use different output and must remain intact.

Include [third-party runtime notices](THIRD_PARTY_NOTICES.md) alongside each
public download or package description. The standalone files embed these
dependencies, so the notice must remain available when the files are shared.

## Before building

1. Read `AGENTS.md`, `src/v4/AGENTS.md`, `docs/V4_STANDALONE_PACKAGING_PLAN.md`, and the [packaging handover](handovers/V4_STANDALONE_PACKAGING_2026-12-10.md). Check `git status`; preserve unrelated work. Do not pull, push, commit, or publish without the user's instruction.
2. Make a task-owned source snapshot under `C:\Nuclei\.codex-temp-nuclei-standalone\<run-id>\work`. Include current uncommitted source inputs, `build`, `design`, `tools`, and `Nuclei-v4`. Build in that snapshot so existing `bin` and `obj` files in the working tree are untouched. Restore packages there if needed; use `--no-restore` only when its assets match the current projects.
3. Keep `dist\gh1` and `dist\gh2` empty before staging the final files. Use `-m:1` because the GH1 shader build is serial and may take several minutes on a fresh output.

## Build GH1

From the snapshot's `work` directory:

```powershell
dotnet build .\src\v4\Nuclei4\Nuclei4.csproj -c Release -f net7.0-windows -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:NucleiStandalone=true
```

Copy only `src\v4\Nuclei4\bin\Release\net7.0-windows\Nuclei4.gha` into `dist\gh1`. The standalone build embeds 12 private assemblies. Do not deliver the loose `bin` folder.

## Build GH2

Build the inner adapter **after GH1**, from the same snapshot. Its `Nuclei4` payload must be the exact GH1 assembly built above:

```powershell
dotnet build .\src\v4\Nuclei4.GH2\Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:BuildYakPackage=false -p:NucleiStandalone=true
```

GH2 scans public types before that adapter's module initializer can resolve embedded dependencies. Therefore the inner adapter alone is **not installable**. Build the outer host, passing the absolute path to the just-built inner adapter:

```powershell
$inner = (Resolve-Path .\src\v4\Nuclei4.GH2\bin\Release\net8.0-windows\Nuclei4.GH2.rhp).Path
dotnet build .\src\v4\Nuclei4.GH2.StandaloneHost\Nuclei4.GH2.StandaloneHost.csproj -c Release -m:1 --no-restore -p:NucleiGh2InnerPath=$inner
```

Copy **only** `src\v4\Nuclei4.GH2.StandaloneHost\bin\Release\net8.0-windows\Nuclei4.GH2.Host.rhp` into `dist\gh2`, renaming that copied file to `Nuclei4.GH2.rhp`. The host embeds the original GH2 adapter, which embeds its 13 private assemblies. Keep the inner adapter's assembly identity; the outer host supplies early GH2 discovery. Do not use the inner adapter as the installation file.

## Verify each update

- Confirm exactly one file in each `dist` directory and record SHA-256 hashes. Check embedded resource counts and that GH2's embedded `Nuclei4` bytes match the GH1 file. A successful compile alone does not establish an installable plugin.
- Rebuild ordinary GH1 and GH2 outputs separately with `NucleiStandalone` unset; check that loose dependencies and the Yak path remain usable. Run relevant negative and conflict checks from the [plan](V4_STANDALONE_PACKAGING_PLAN.md).
- Test each new file in a fresh, isolated Rhino 9 setup and a fresh process. Confirm startup, component discovery, saved definitions, GPU output, and restart persistence. Test GH1/GH2 coexistence and migration before calling a release complete. Record exact files, hashes, host version, observations, and any unverified checks.

## Install in Grasshopper

**Public Package Manager route:** In Rhino 9 on Windows in modern .NET mode,
update **Nuclei4** to 4.2.1, then install **Nuclei4-GH2** 4.2.1. Restart Rhino
before opening either editor. The GH1 4.2.1 modern-.NET GHA is the exact
payload embedded in the GH2 host. Remove any older direct-file `Nuclei4.gha`
or GH2 plugin registration to avoid duplicate discovery. The old public GH1
4.2.0 binary conflicts with the GH2 host when GH1 opens first.

**GH1:** Open Rhino 9 in modern .NET mode and open Grasshopper 1. Drag a **copy** of `dist\gh1\Nuclei4.gha` onto the GH1 canvas. GH1 may move the dropped file into its `Libraries` folder; keep the delivery original. Restart Rhino/Grasshopper and check that the `Nuclei4` tab and components appear. For an update, replace the previously installed `Nuclei4.gha` in the active GH1 Libraries folder, then restart; avoid duplicate copies in multiple search paths.

**GH2 direct-file alternative:** Open Grasshopper 2, run `GH2Plugins`, choose **Install…**, and select `dist\gh2\Nuclei4.GH2.rhp` (the outer host file). Restart Rhino/GH2 and check Nuclei components and a working example. Do not install this direct file alongside the Yak package. GH2 canvas drop has not been verified.

The public GH2 Yak is `Nuclei4-GH2` 4.2.1 (`rh9_0-win`), SHA-256 `57AF374646D5C07E8F7E9DBC43624361F988551D39B14DF687014A2EED0884E7`. It contains the tested outer host SHA-256 `25DD76D50192B09BD41185AAA306DBB789D9AEF5E7FD0D65FFEDFAF89C74087C`. A local Package Manager upgrade from public GH1 4.2.0 to 4.2.1 followed by GH2 Yak installation passed cold GPU, both editor orders, and an approved Gradient Map viewport/close check. See [the release audit](handovers/GH2_PUBLIC_RELEASE_AUDIT_2026-12-11.md).
