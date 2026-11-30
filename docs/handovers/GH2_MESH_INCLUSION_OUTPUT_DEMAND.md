# GH2 Mesh Inclusion Output Demand Handover

Updated 2026-11-28 15:17 Europe/Bucharest

- Task ID: GH2-61; status: verifying.
- Objective: match current V4 Mesh Inclusion output demand, avoiding owners and tree construction when outputs are disconnected; preserve independently demanded position/index trees and inverted selection grouping.
- Authorization/exclusions: covered by the user's local full-port request. Scope is `Nuclei-v4/Nuclei4.GH2/Gh2VoxelMeshInclusion.cs`, this handover and `docs/ACTIVE_WORK.md`. Preserve all unrelated work. No GH1 source, renderer, archive, UI changes, GitHub operations, commits, installation or publication.
- Contract/source: root and `Nuclei-v4/AGENTS.md`; `docs/V4_PRESERVATION_CONTRACT.md`; current V4 `Nuclei-v4/Nuclei4/Voxel_MeshInclusion.cs`.
- Starting tree: see `docs/ACTIVE_WORK.md`; GH2 adapter and unrelated shared V4 edits pre-existed. Do not reset/rewrite them.

## Implementation

- Independently detect `positionsDemanded` and `indicesDemanded` from each GH2 output's recipients.
- Allocate owners only if either tree is demanded and selection is not inverted.
- Always emit selected voxel field; return before building trees if neither tree is demanded.
- Construct, populate and set each tree only when its output is demanded.
- Preserve V4 first-containing-mesh owner, active ordinal indexing and inverted-selection branch 0.

## Verification

- Release+Yak build: pass, 0 warnings/0 errors. Log `.codex-temp-gh2-reference/gh2-nov28-mesh-inclusion-demand-build.log`.
- GH2 PluginServer load and all 41 exported constructors: pass. Log `.codex-temp-gh2-reference/gh2-nov28-mesh-inclusion-demand-constructors.log`.
- Slime Intro restore: pass, 10 GH2 components, 10 wires, Count=1000. Log `.codex-temp-gh2-reference/gh2-nov28-mesh-inclusion-demand-slime-archive.log`.
- Yak: 24 entries, no Rhino/GH host DLLs, embedded fresh GH1 exact (`1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`). Current RHP/Yak hashes: `872FBB9F3BFE1035D8153849CC2DD8731695D381D370F7F9D7B12B6561210848` / `AEDB3D9FDF0C3C91521180F9E50C3FC90B61C1BC35B4C989FD7699B3786D3555`.
- Focused no-output headless normal/invert paths complete with 0 connected trees; code assertions cover independent gates and conditional tree operations. Script/log `.codex-temp-gh2-reference/test_gh2_mesh_inclusion_output_demand.ps1` / `.codex-temp-gh2-reference/gh2-nov28-mesh-inclusion-demand.log`.
- Initial probe limitation (resolved): constructing actual Rhino Mesh instances needs `rhcommon_c` and fails outside Rhino (`0x8007045A`). The first PowerShell reflection attempt to connect output recipients also failed because its proxy arrives as `PSObject`, not `IParameter`; the typed C# bridge above resolves the output-connection test. Real mesh containment and full GH1 parity remain unverified.

## Next steps

1. Use Rhino to verify real mesh containment, first-owner behavior, output values and tree paths against V4, including no-match and multi-mesh cases.
2. Continue the ordered GH2 port and retain all remaining Rhino acceptance gates in `docs/ACTIVE_WORK.md`.## Typed connected-output runtime check (2026-11-29 17:01 Europe/Bucharest)

- Added no production changes. A temporary typed C# bridge connects real GH2 Generic Parameter recipients and runs each case in a fresh process, avoiding cross-document cached-state contamination observed when multiple inert documents were solved sequentially in one process.
- On a 2x1x1 full-domain field and an empty Mesh[] input, positions-only, indices-only and both-output cases each complete without faults, return empty output trees and publish output 0 with ActiveCount=0. The inverted both-output case returns ActiveCount=2, one output branch with centers `(0.5,0.5,0.5)` and `(1.5,0.5,0.5)`, and ordinal indices `0,1`.
- The both-output/no-output-0-recipient case also completes with empty trees. Fresh build passes 0 warnings/0 errors. Logs: `.codex-temp-gh2-reference/gh2-mesh-demand-isolated-cases.log`, `.codex-temp-gh2-reference/gh2-mesh-demand-both-no-field.log`, build `.codex-temp-gh2-reference/gh2-mesh-demand-recheck-build.log`; ignored harness `.codex-temp-gh2-reference/mesh-demand-recheck/`.
- This closes the previously untested independent output-recipient and empty-tree paths. It does not verify real Rhino mesh containment, first-owner selection or full GH1 branch-path parity; retain those Rhino gates.