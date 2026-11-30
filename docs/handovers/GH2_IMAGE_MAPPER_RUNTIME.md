# GH2 Image Mapper Runtime Handover

Updated 2026-11-27 11:54 Europe/Bucharest

- Task ID: GH2-17; status: verifying.
- Objective: execute the actual GH2 Image Mapper component through installed GH2 9.1 with a deterministic tiny image and check the mapped V4 field values.
- Authorization: local Nuclei V4 to GH2 port; no Rhino window/UI, installation, GitHub operations or publication.
- Source contract: current reviewed V4 `Voxel_ImageMapper`, shared `GpuImageMapper`, current GH2 `Gh2VoxelImageMapper`.
- Harness/log: `.codex-temp-gh2-reference/test_gh2_voxel_extractors_process.ps1`, `.codex-temp-gh2-reference/gh2-voxel-extractors-process.log`.
- Fixture: full 2x2x1 XY voxel field; four packed BGRA pixels forming a black/white checker pattern; V4 Type 0 and target endpoints 0/1.
- Archive roundtrip: created a valid 2x2 PNG fixture, stored it in the actual GH2 component, saved a `.ghz`, and reopened it with the plugin registered through GH2 `PluginServer`. The restored component decoded the embedded 125-byte PNG to the same four BGRA pixels, 2x2 dimensions and `fixture.png` name. Marker `VOXEL_IMAGE_MAPPER_ARCHIVE_HOSTLESS=PASS`.
- Limitation: the image bytes were injected into component state by reflection to isolate Process from the Eto file picker. The runtime mapper and component archive restore are covered, but the user menu, picker interaction, saved GH1 migration, image error handling and Rhino component UI remain unverified.
- Next action: continue on independent component Process checks; reserve the Eto picker, error UI, and converted GH1 saved-data behavior for Rhino-host verification.
