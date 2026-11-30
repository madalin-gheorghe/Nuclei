# GH2 Preview Lock Lifecycle Handover

Updated 2026-11-29 10:16 Europe/Bucharest

- Status: investigating; no source change made.
- V4 voxel, particle, and trail preview components suppress preview when their GH1 component is locked, in addition to hidden state.
- GH2 `Gh2VoxelPreviewComponent`, `Gh2ParticlePreviewComponent`, and `ParticleTrailPreview` currently gate on hidden state and missing input, not lock state.
- Installed Rhino 9 GH2 9.1 reflection of `Grasshopper2.Components.Component` and `Grasshopper2.Doc.ActiveObject` found no public or nonpublic `Locked`/`IsLocked` member. `Component` implements `IDocumentObject`, `IStorable`, `IBakeAware`, and `IGuidAware`; it does not implement `ILockableObject`.
- GH2 9.0 reference XML documents `ILockableObject` as a way to lock selected object properties, not as a component/document-object lock state. No supported GH2 component lock signal is established.
- Relevant files: `Nuclei-v4/Nuclei4.GH2/Gh2VoxelPreviewComponent.cs`, `Nuclei-v4/Nuclei4.GH2/Gh2ParticlePreviewComponent.cs`, `Nuclei-v4/Nuclei4.GH2/TrailWorkflowComponents.cs`, and V4 references `Nuclei-v4/Nuclei4/Preview_Voxel.cs`, `Nuclei-v4/Nuclei4/Preview_Particle.cs`, `Nuclei-v4/Nuclei4/Preview_Particle_Trails_GPU.cs`.
- Next: check the matching Rhino-host UI/API for a built-in component lock state; if GH2 has no such feature, record this as a host capability gap rather than inventing an incompatible lock control. Keep viewport pixels and timing as Rhino checks.
- No Rhino UI, project build, GitHub action, commit, install, or publication was performed for this audit.

## Source recheck and current Rhino surface observation (2026-11-29 11:20 Europe/Bucharest)

- A second read-only comparison of V4 voxel/particle/trail locked-state gates against GH2 confirms the same gap: V4 suppresses drawing while its preview component is locked, but GH2 code checks Hidden state only. The installed GH2 9.1 API surface previously inspected did not expose a component lock property/event; no reliable source-only implementation is justified yet.
- Other inspected lifecycle paths still show no new concrete mismatch: hidden/null/disconnected/document-change state clears or unregisters frames; show schedules delayed expiration; renderer caches key the reviewed V4 fields; particle and trail defaults match the source.
- Current Rhino 9 window inventory lists GH1 Slime Intro and a second empty Rhino 9 document. Selecting the GH1 Slime Intro window for a read-only screenshot produced black surfaces and no accessibility tree. No UI input was sent and no Rhino acceptance is claimed.
- Remaining host checks: component lock, hide/show, removal/re-add, document switching, live GPU resource cleanup, matched-frame voxel/particle/trail appearance, trails on/off, and synchronized 5% timing. Keep GH2-04 open.
