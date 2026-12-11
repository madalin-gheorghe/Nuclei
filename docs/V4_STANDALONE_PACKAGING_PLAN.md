# Nuclei 4 standalone packaging plan

Status as of 2026-12-03. Design and verification plan only. No standalone build or Rhino test has been run for this plan. The [implementation prompt](handovers/V4_STANDALONE_PACKAGING_AGENT_PROMPT.md) gives the next agent the task and its boundaries.

## Deliverables and scope

Produce two independent downloads for Rhino 9 on Windows in modern .NET mode. Each delivery directory contains exactly one plugin file. Required private DLLs load from embedded resources without being extracted to disk. Rhino supplies its SDK/runtime and Windows supplies native Direct3D. Examples and documentation are separate downloads. GH1 .NET Framework support is outside the first pilot. Retain the normal net48 build.

| Target | Standalone file | Install route to verify |
| --- | --- | --- |
| Grasshopper 1 | `Nuclei4.gha` | Drop onto the GH1 canvas, then restart Rhino to confirm the install persists. |
| Grasshopper 2 | `Nuclei4.GH2.rhp` | Run `GH2Plugins`, choose **Install…**, and select the file. Try a GH2 canvas drop in a separate clean session and record what happens. |

[Grasshopper developer confirmation for `.gha` drag and drop](https://discourse.mcneel.com/t/grasshopper-assembly-file/16232/3) · [McNeel's GH2 installation guide](https://developer.rhino3d.com/en/guides/grasshopper2/getting-started/#testing-your-plugin)

## 1. Capture the baseline and isolate the work

1. Read the [V4 rules](../src/v4/AGENTS.md), [preservation contract](V4_PRESERVATION_CONTRACT.md), [review guide](../src/v4/REVIEW_GUIDE.md), and [GH2 cold-start findings](handovers/GH2_COLD_GPU_DEPENDENCY_2026-12-03.md). Run `git status --short --branch`, `git rev-parse HEAD`, and `dotnet --version`. Record the existing dirty files, SDK, Rhino version, and GPU. Update the V4 active-work record before implementation, preserving entries for other work.
2. Use a task-owned run root such as `C:\Nuclei\.codex-temp-nuclei-standalone\<run-id>`. Keep `baseline`, `work`, `dist\gh1`, `dist\gh2`, and `evidence` separate. Keep artifacts and logs outside tracked release inputs. Build in a task-owned source snapshot of the current inputs if a normal build could replace existing binaries. Include needed uncommitted inputs and preserve the relative paths to `build`, `design`, and `tools`. The shader compiler is invoked from a project-relative `bin\Release\net8.0-windows` path, so check that path before redirecting SDK output directories globally.
3. If an existing local Yak archive is available, record its full path and SHA-256. Compare the adapter inside the archive with the staged baseline before treating that archive as current. A package left in `bin` may predate the runtime beside it. Capture the normal GH1/GH2 output inventory and compare any pre-existing build or preservation failures with the candidate.

Run the ordinary commands from the task-owned source root and capture the logs. These are baseline and regression commands. They are executable today, but have not been run for this plan.

```powershell
dotnet build .\src\v4\Nuclei4\Nuclei4.csproj -c Release -f net7.0-windows -m:1 -p:SkipGrasshopperInstall=true
dotnet build .\src\v4\Nuclei4\Nuclei4.csproj -c Release -f net48 -m:1 -p:SkipGrasshopperInstall=true
dotnet build .\src\v4\Nuclei4.GH2\Nuclei4.GH2.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true -p:BuildYakPackage=false
```

[GH1 project](../src/v4/Nuclei4/Nuclei4.csproj) · [GH2 project](../src/v4/Nuclei4.GH2/Nuclei4.GH2.csproj) · [Build guide](BUILD.md)

For a same-revision local Yak comparison, run the following only in a disposable source/output snapshot. The existing target deletes matching Yak files and manifests from its output directory before packaging. Use an independently verified task-owned install if the archived build needs a runtime replay. Archive extraction alone proves the payload inventory.

```powershell
dotnet build .\src\v4\Nuclei4.GH2\Nuclei4.GH2.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true -p:BuildYakPackage=true
```

## 2. Add opt-in packaging and validate the files

1. Build GH1 first, then GH2 from the same Release inputs. Use an opt-in mode on the two entry projects with a separate intermediate/output location or an equivalent isolated build. Keep the normal entry points and Yak targets as the default. Expose one repeatable command per artifact. Record both exact commands in the implementation handover. The standalone command must fail on an unsupported runtime or a missing required staging path.
2. Collect implementation DLLs from resolved references after `ResolveReferences` and before `AssignTargetPaths` and resource naming. `@(ReferenceCopyLocalPaths)` or explicit project target outputs are starting points. Use stable `LogicalName` values and disable satellite culture inference for these binary resources. Confirm the ordering on a clean build. GH2's `StageV4DependencyForRhino` and `ValidateNucleiRuntimeBundle` run after `Build`, including when `BuildYakPackage=false`. Preserve that loose-DLL path for normal builds. Check how opt-in MSBuild properties propagate to GH2's GH1 `ProjectReference` and set that boundary explicitly so each build uses the intended GH1 variant.
3. Generate an internal inventory keyed by assembly identity. Record resource name, full assembly identity, module version ID (MVID), and SHA-256 from the input bytes. Use the existing expected versions as the starting point. Validate missing, duplicate, or incompatible inputs before producing the candidate. Verify the final artifact contains the expected resource names and payload hashes. Keep the external inspection report in `evidence`, outside the one-file delivery directories. Check redistribution notices for any bundled dependencies.

| Payload group | Assembly names | Current expected version |
| --- | --- | --- |
| Shared Nuclei runtime | `Nuclei4.Core`, `Nuclei4.Gpu.Abstractions`, `Nuclei4.Gpu.D3D11`, `Nuclei4.Display.Abstractions`, `Nuclei4.Display.D3D11` | `4.2.0.0` |
| SharpGen | `SharpGen.Runtime`, `SharpGen.Runtime.COM` | `2.0.0.0` |
| Vortice math | `Vortice.Mathematics` | `1.4.0.0` |
| Vortice DirectX | `Vortice.DirectX`, `Vortice.DXGI`, `Vortice.D3DCompiler`, `Vortice.Direct3D11` | `2.4.1.0` |
| GH2 only | `Nuclei4`, currently the GH1 build staged as `Nuclei4.dll` | Current matching Nuclei assembly version |

Expect 12 private assemblies for GH1 and 13 for GH2 on the audited build. Reconcile any difference against actual managed references before changing the allowlist. Exclude RhinoCommon, Rhino.UI, Eto, GH_IO, Grasshopper, Grasshopper2, framework assemblies, and Windows native DLLs from embedding. Stage exactly `dist\gh1\Nuclei4.gha` and `dist\gh2\Nuclei4.GH2.rhp`. Verify that discovery and runtime work with only that file in each delivery directory, including without `.deps.json` or `.runtimeconfig.json` sidecars.

[GH1 project](../src/v4/Nuclei4/Nuclei4.csproj) · [GH2 staging and version checks](../src/v4/Nuclei4.GH2/Nuclei4.GH2.csproj)

## 3. Prove the loader in each host

1. Embed the original managed assembly bytes. Preserve identities, resources, and embedded shaders in their owning assemblies. Use a standalone-only early bootstrap whose startup code can run without private types already resolved. Resolve only the embedded names in the plugin's active `AssemblyLoadContext`. Return the same compatible loaded assembly on repeated requests. Avoid a resolver that selects the first simple-name match from any context or that broadly intercepts Rhino or framework assemblies.
2. Start with GH1. Keep the existing `GH_AssemblyPriority` behavior in `Properties/NucleiIcon.cs`. Test component discovery to prove initialization happens early enough. Review `GpuComputeSmokeTest` for its disk-based fallback and use of `Assembly.Location`, which can be empty for an assembly loaded from a stream. Verify standalone startup without letting a disk copy mask an unresolved embedded dependency.
3. Add GH2 after GH1 works independently. Retain GH2's disk bootstrap for the normal build. In standalone mode load and validate the seven SharpGen/Vortice DLLs before the Nuclei runtime, following the existing pinning order. Retain useful repair errors for missing or incompatible dependencies. Use the same compiled shared libraries in both artifacts. Prototype embedding the exact standalone GH1 assembly as GH2's `Nuclei4` payload before considering a different build with the same identity. Inspect the GH2 compile-time references and the loaded identities at runtime.
4. Prove compatibility in a single Rhino process in both open orders. Compare assembly identity, MVID, and load context before and after each editor opens, and confirm the same runtime instances are used where types cross hosts. Check the candidate file hash and each payload hash outside the loader as well. If a previously loaded library has matching name/version but different content, surface the conflict with an update/restart diagnostic. If Rhino cannot discover GH1 after GH2 has loaded its shared assembly, record the exact failure and check the smallest supported loader change first. Keep the release gate pending if resolving it would require extracting DLLs, changing public identities, or rewriting the GH2 dependency on GH1.

[GH1 load priority](../src/v4/Nuclei4/Properties/NucleiIcon.cs) · [GH1 GPU smoke test](../src/v4/Nuclei4.Gpu.D3D11/GpuComputeSmokeTest.cs) · [GH2 runtime bootstrap](../src/v4/Nuclei4.GH2/NucleiRuntimeBootstrap.cs) · [Microsoft assembly load contexts](https://learn.microsoft.com/en-us/dotnet/core/dependency-loading/understanding-assemblyloadcontext) · [In-memory loading API](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.loader.assemblyloadcontext.loadfromstream?view=net-8.0)

## 4. Verify in Rhino 9

Use a task-owned Rhino setup with a real GPU and an empty staging directory per candidate. Start Rhino in modern .NET mode. Before changing registrations or starting a Grasshopper editor, verify the plugin search roots, settings, and autosave paths are task-owned. Leave the user's Rhino process and installed plugins alone. Use one fresh process per install scenario and copies of saved definitions. Record the exact Rhino build, runtime, GPU, staged and loaded identities, paths, and hashes.

| Check | Pass condition |
| --- | --- |
| Content and negative checks | Inspect the delivery directories, embedded inventory, and loaded assemblies. Confirm private dependencies have no loose source and Rhino SDK assemblies resolve from the installed host. Use separate test inputs to check a missing payload, a wrong dependency, and a same-version/different-MVID conflict. Confirm each yields a useful diagnostic. Rebuild normally after the standalone build and confirm ordinary output does not acquire standalone resources or behavior. |
| GH1 independent | With GH2 candidate unregistered, open GH1, drop `Nuclei4.gha` on its canvas and record the prompt, installed path, and catalogue. Restart Rhino and rediscover the components. Open copies of [Slime Intro](../examples/v4/01_Slime%20Intro.gh) and [3D Intro](../examples/v4/14_3D%20Intro.gh). Reset, advance, confirm GPU status and changing output, and capture visible planar and 3D previews. |
| GH2 independent | With no GH1 candidate on the probing paths and GH1 unopened, register `Nuclei4.GH2.rhp` through `GH2Plugins` → **Install…**. Restart Rhino, confirm the registered path and catalogue, open a copy of [Slime Intro](../src/v4/Nuclei4.GH2/Examples/Slime_Intro.ghz), and capture visible preview. In a separate cold Rhino process, repeat Growth 1 Reset0 → continuous Run3 with GH1 unopened. Save and reopen a copy of an existing `.ghz` and compare objects, wires, and values. |
| GH2 canvas experiment | Start a separate clean session with the adapter unregistered, drop the `.rhp` onto the GH2 canvas, and record the observed action. If it registers, prove discovery and persistence after restarting. A failed or unsupported drop leaves `GH2Plugins` as the supported installation path. |
| Coexistence | Test both standalone files in the same Rhino process, GH1 first and GH2 first, using a fresh process for each order. Confirm discovery in both editors, real GPU output, compatible shared assembly identities, and migration of a GH1 graph into native GH2 components with usable data. Test standalone GH2 alongside the available existing GH1 Yak release. Record either successful coexistence or an actionable version-conflict diagnostic. |
| Yak regression and rollback | Compare the existing archive hash if available. Inspect normal packaging output for the expected loose dependencies and confirm that the normal package loads in a task-owned setup. Use a disposable copy if a local Yak rebuild or install is needed. Remove only task-owned standalone registrations/files, restart, and confirm the normal Yak path still loads. |

### Reuse existing checks without masking sidecars

- The [GH2 interface runner](../tools/Nuclei.Gh2Validation/RunInterfaceReview.ps1) stages a GH1 library and hashes loose `Nuclei4.dll` and `Nuclei4.Gpu.D3D11.dll` even with `-Gh2Only`. Its registration uses a private include file. Use it as-is for the loose-bundle baseline only. To reuse it for a standalone candidate, skip GH1 staging in the standalone cold branch and record embedded payload identities and hashes. Keep the candidate directory one file. Use the actual UI for installation, restart persistence, and visible preview. Read the runner's isolation preflight before using it.
- The known loose-bundle Growth 1 replay is shown below. Set `$looseBundle` to the verified task-owned folder that holds the adapter and its DLLs. The `coldgpu04` fixture is `reviews/GH2-layouts/04_Growth_1_Layout_Review/04_Growth 1.ghz`. If that file is unavailable, record the missing fixture and recover it from an authorized local source. Preserve the original and use a copy in the run.

  ```powershell
  powershell -NoProfile -File .\tools\Nuclei.Gh2Validation\RunInterfaceReview.ps1 -Mode coldgpu04 -Gh2Only -PluginDirectory $looseBundle -TimeoutSeconds 100
  ```

- The [bootstrap checks](../tools/Nuclei.Gh2Validation/CheckRuntimeBootstrap.ps1) cover clean, old-first, new-first, mixed/missing bundle, and mixed/missing GPU cases for loose files. Use the matching loose baseline for those cases. Add equivalent standalone checks using test payloads and a fresh process per case. The in-host open-order checks remain required.
- The [GH1 definition validator](../tools/Nuclei.DefinitionValidator/README.md) is a reference for Rhino automation. Check its staging inputs and report output path before reuse. Point it at disposable definition copies and keep any extra test plugins out of the independent one-file proof.
- Compare the affected GUIDs, public/Goo identities, and shader resources with the same-revision normal build using the [V4 preservation verifier](../tools/Verify-V4Preservation.ps1) where its assumptions apply. The verifier has historical baseline differences documented in the review guide. Record pre-existing differences and candidate differences separately. Preserve the existing expected values.

[GH2 cold-start evidence](handovers/GH2_COLD_GPU_DEPENDENCY_2026-12-03.md) · [GH2 isolation preflight](../tools/Nuclei.Gh2Validation/isolated_archive_profile_preflight.py) · [V4 review guide](../src/v4/REVIEW_GUIDE.md)

## Acceptance and rollout

For each check, record `pass`, `fail`, or `blocked`, the candidate hash, exact command or UI steps, fixture and evidence path. Keep build logs, an embedded-assembly inventory, the runtime load evidence, and preview captures. Reuse earlier behavioral evidence as reference and rerun checks affected by the new packaging. A successful build or an in-memory load in a console alone cannot establish plugin discovery, installation, or GPU behavior in Rhino.

The [V4 release rule](../src/v4/AGENTS.md#release-packaging) takes effect when both standalone files pass their independent install and runtime checks, the coexistence checks, and the Yak regression check. GH2 can pass using the documented install dialog. Advertise GH2 canvas installation only if the drop also succeeds and persists after restart. If a required check fails or the isolated host cannot be used, retain the exact blocker and keep the release gate pending. Continue independent checks where possible.

Once accepted, use the two verified standalone formats for future V4 direct downloads and document the tested install instructions. Keep existing Yak releases available. Treat any future change to how Yak packages the runtime as separate release work.
