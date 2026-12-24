# Nuclei 5 internal development baseline

The project owner accepted private 5.0.0-preview.1 for continued Grasshopper 1 development on 23 December 2026. Use this as the regression reference. Public release and renderer GOLDEN approval remain open.

## Where to continue

1. Start new work from the documented baseline on `codex/nuclei5`. The frozen source is commit `872d5d4e0bd77561ea19f621e1921d418cb53fc3`. The documentation commit immediately above it changes no production code. Keep the original experiment checkout and V4 intact.
2. Work in [src/v5](README.md). Follow the [preview build notes](preview/README.md) for renderer changes. Build into separate output and compare against the frozen installation. Rebuilding can produce different DLL hashes. Give changed binaries a new candidate identity and separate evidence.
3. On the original Windows machine, read `backups/nuclei5-stable/sr3-preview1-872d5d4/START-HERE.md` under the main repository root. This private backup is intentionally absent from GitHub. Verify its SHA-256 manifest before using it. If unavailable, request the private archive before claiming binary equivalence.
4. Continue feature development. For the next renderer check, first compare a manual viewport with a simultaneous automated capture of the same view. Match camera, field revision, display mode and viewport ID. Reproduce the black capture before changing shaders.

## Frozen environment and identity

Rhino 9 SR3 for Windows 9.3.26349.09001, GH1 assembly 9.3.26349.9001, .NET 10.0.16, Radeon 660M driver 32.0.21030.11004. The installed package matched all 15 manifest entries.

| Artifact | SHA-256 |
| --- | --- |
| Nuclei5.gha | `269AD30BFD4CF23A9816A05897BE381C784B721A4970F606F2534726125A60EF` |
| Nuclei5.Display.D3D11.dll | `12ADF70BD7C9110D7D5A9E4F65E00471DB2D28159E6A472A0FCAE63C2D11EC41` |
| Private Windows Rhino 9 Yak | `C5EB935F5AD86F4B8D67A9758B4C972D2560BD68DAA03B6E8F55FBED3D4EF678` |

## Evidence and limits

Both 03 Slime RD Feedback and the current edited 03A Live Controls passed three cold Explorer double-clicks and three fresh File → Open trials each. All 12 observed at least 60 seconds after first draw, ten paired advances, normal exit code 0 and zero correlated faults. The original crash did not recur. Its cause remains unknown. The first 03 observer needed correction after startup. CHECK independently verified raw counters for the first four trials. Its live repeats were blocked by desktop automation timeouts.

The owner confirmed visible surfaces and translucent volumes in the four-view layout after Zoom Extents. Automated maximized captures had shown a black viewport. The forced translucent request retained an opaque last-draw reading. Capture failure and camera setup remain hypotheses.

Before formal acceptance, finish the 15 outstanding opening rows (two plain controls, three warm, six alternate-host and four independent), establish isolated starts without installed V5 leakage, and run the complete visual, growth, restart and performance suites on the same candidate. Historical timing data used a different renderer. Full release qualification also requires the 74-gate process.
