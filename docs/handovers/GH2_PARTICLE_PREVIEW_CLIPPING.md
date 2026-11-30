# GH2 Particle Preview Clipping Parity

Updated 2026-11-28 16:25 Europe/Bucharest

- Task: GH2-04 preview parity; status: verifying.
- Objective: match the GH1 V4 CPU particle preview clipping-box inflation.
- Authorization/exclusions: user's full local V4-to-GH2 port request. Preserve GH1 and unrelated work; no GitHub operations or commits. No Rhino document changes.
- Contract/source: `Nuclei-v4/AGENTS.md`, `docs/V4_PRESERVATION_CONTRACT.md`, current `Nuclei-v4/Nuclei4/Preview_Particle.cs`, `Nuclei-v4/Nuclei4/Particle.cs`.
- Starting revision and state: `main` per `docs/ACTIVE_WORK.md`; working tree already contains existing GH1, renderer, and GH2 changes. Task-owned files are `Nuclei-v4/Nuclei4.GH2/Gh2ParticlePreviewComponent.cs`, this handover, and `docs/ACTIVE_WORK.md`.
- Finding: GH1 fallback and `ParticlePreviewCache.CompleteBuild` inflate particle clipping by `Math.Max(Globals.voxelSize, 1.0)`. GH2 instead derives inflation from the largest `parentVoxel.voxelSize` present on the particles. This changes the bounding volume/viewport framing for lists whose parent voxel size differs from the shared V4 global.
- Implementation: use `Math.Max(Globals.voxelSize, 1.0)` for GH2 CPU fallback clipping inflation; leave particle positions, colors, point sizes and GPU frames unchanged.
- Acceptance: source contract confirms exact V4 formula and no per-particle override; Release+Yak build, component constructors, Slime Intro restore, and Yak integrity. Direct PointCloud/clipping runtime remains Rhino-hosted because native RhinoCommon fails in standalone PowerShell.
- Implementation and verification (2026-11-28): GH2 now uses V4's exact shared-global inflation formula. Source audit passes and confirms no `parentVoxel.voxelSize` override remains in `CreateDisplayFrame`. Release+Yak build passes 0 warnings/errors (`.codex-temp-gh2-reference/gh2-particle-preview-clipping-build.log`); all 41 exported constructors pass; Slime Intro restores 10 GH2 components/10 wires/Count=1000; Yak has 24 entries, no Rhino/GH host DLLs, embeds the current RHP and fresh GH1 `Nuclei4.gha` SHA `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`. Current combined RHP/Yak SHA-256 `67CCBBD44335AE9E20F6695C856F1463C600A1C3C1FDA41706677CC385005D43` / `0C15795E311E132A3B9A3B2AA8553085FA1D0D2825718EBF8C76CDB2A1F06484`.
- Immediate next action: do a short Rhino-hosted preview/framing comparison once the GH2 editor is separately open; meanwhile continue the next independent hostless V4 parity audit.
- Rollback: revert only the task-owned clipping inflation edit in `Gh2ParticlePreviewComponent.cs`.
- Unresolved: compare actual GH1/GH2 clipping and visible framing in Rhino once the GH2 editor is available; current window inventory has only the GH1 Slime Intro editor.

Latest combined package after trail CPU fallback parity: RHP/Yak SHA-256 077BD0A173FC52B1E12BC57A7CB5EC7768ECB201AFB1C3D7B88DB1F6B3C9AE5C / 80010400C610BDAB7EEC6446370B81B0C388EAAD00E9CFC231EBE09DA52226BA; Yak has 24 entries, zero host DLLs, exact RHP and fresh GH1 reference.

