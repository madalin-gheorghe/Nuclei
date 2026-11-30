# GH2 Construct Voxels Runtime Handover

Updated 2026-11-27 12:08 Europe/Bucharest

- Task ID: GH2-02; status: verifying.
- Objective: verify GH2 Construct Voxels Process defaults and custom dimensions, the V4 single-instance document rule, and its purple full-grid bounding-box preview data.
- Authorization: local V4-to-GH2 port; no Rhino UI, installation, GitHub operations or publication.
- Source contract: reviewed V4 `Voxel_Constructor.SolveInstance` and `VoxelGridData.CreateFullDomain`; GH2 `ConstructVoxels.Process`.
- Harness/log: `.codex-temp-gh2-reference/test_gh2_construct_voxels_process.ps1` and `.codex-temp-gh2-reference/gh2-construct-voxels-process.log`.
- Default case: actual GH2 solution and component complete without fault; output is 100x100x1, voxel size 1, active count 10,000, matching V4 component defaults.
- Custom case: actual GH2 solution and component complete without fault; size 2.5 and dimensions 3x2x4 produce 24 active voxels.
- Duplicate rule: two instances can be inserted into the GH2 document, but before the first GH2 solution's component processing, `BeforeProcess` keeps the first document-order instance and removes later copies. The post-solution document contains one component and no fault. This is the GH2 equivalent of V4's one-instance rule; removal timing is first-solution rather than V4's immediate add callback.
- Preview data: after the custom case, the component is display-capable and stores the correct full-grid intervals X `[0,7.5]`, Y `[0,5]`, Z `[0,10]`. The component draws the box in V4 purple. Calling RhinoCommon `Box.BoundingBox` in the hostless process fails at native `rhcommon_c` initialization (`0x8007045A`), so actual `DisplayBounds` and viewport drawing are not verified here.
- Build/package: Release plus local Windows Yak succeeded with 0 warnings/errors (`.codex-temp-gh2-reference/gh2-construct-voxels-parity-yak-build.log`). RHP SHA-256 `B9D9181DD6A25D45697D8386B4A086DA52BF9567BF8AA92EF9072FDFCB429390`; Yak SHA-256 `CAB437C57E9A56C4D1A5FDB8EF447BAC1D267C05998B202112B829FD7778F6C1`. Package has 24 entries, no RhinoCommon/Rhino.UI/Eto host assemblies, embeds the same RHP hash and fresh GH1 `Nuclei4.gha` hash `095A32DCB12D791B468E80F49791728DF30D9483CB5513D28B0952E8C67F306C`.
- Marker: `CONSTRUCT_VOXELS_PROCESS_HOSTLESS=PASS`.
- Next action: visually check the purple Construct Voxels box and normal duplicate insertion in Rhino, then run the connected slime graph with nonzero particles and compare against the fresh GH1 reference.

## V4 status-message parity (2026-11-27 12:52 Europe/Bucharest)

- V4 `Voxel_Constructor.SolveInstance` sets `Message` to `Voxels: N` using a `long` product of the normalized dimensions. GH2 `ConstructVoxels.Process` now emits the equivalent informational remark with the same dimensions and arithmetic width.
- Updated the actual installed GH2 9.1 solution probe to assert the remark. It passes the defaults (`100x100x1`, 10,000 active, `Voxels: 10000`) and custom case (`3x2x4`, size 2.5, 24 active, `Voxels: 24`). Single-instance removal, field dimensions, and stored box intervals continue to pass. Log `.codex-temp-gh2-reference/gh2-construct-voxels-count-message.log`.
- Release+Yak build passed with 0 warnings/errors; log `.codex-temp-gh2-reference/gh2-voxel-count-message-yak-build.log`. Current RHP/Yak SHA-256 `181BD491A4D91916964681728117D5E409BBE98CD29D66B384DC98F6167AA9C6` / `00D9CC8348FA59493F959717AC448F03F10C08A704E23DA5976E48D68E3F3AE6`. Yak integrity: 24 entries, no Rhino host DLLs, embeds the exact RHP and fresh GH1 reference SHA `517FBF0095274A7B60AD2819A0240318EFAC68200890BC8EF94D960F04F6A47F`.
- This is component-message and stored display-data evidence from the GH2 headless solution. Live Rhino viewport and nonempty particle execution remain open.
