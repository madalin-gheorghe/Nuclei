# Nuclei icon authoring kit

Specification: [GH2_ICON_DESIGN_SYSTEM.md](../../docs/GH2_ICON_DESIGN_SYSTEM.md). Shared data: `design/nuclei-icons/`.

```powershell
node tools/Nuclei.IconDesignSystem/create.cjs --name NewParticleVector --recipe particle-extractor --glyph vector --out docs/icon-work/NewParticleVector
pwsh -NoProfile -File tools/Nuclei.IconDesignSystem/Build-Icon.ps1 -SourcePath docs/icon-work/NewParticleVector/NewParticleVector.svg -OutputDirectory docs/icon-work/NewParticleVector/built
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/Nuclei.IconDesignSystem/Validate-Icons.ps1 -Production
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/Nuclei.IconDesignSystem/Test-Validation.ps1
```

Authoring needs Node (built-ins only), PowerShell 7 and the installed Rhino 9 GH2 SDK. Production validation uses Windows PowerShell with no external packages or Rhino session. The Windows GH2 project invokes this validator before building.

`Build-Icon.ps1` is the public build entry point. It validates drafts and reads the palette mix from tokens before invoking the internal `Build-Native.ps1`. It writes native archives, light/dark SVGs, roundtrip evidence and a draft receipt; it never installs or registers artwork.

`bootstrap.cjs` is a guarded, one-time baseline initializer. Do not rerun it to replace references. `freeze-inputs.cjs` is an explicit maintenance operation after an authorized design-system version review, not a repair for failing checks.

The initial smoke checks are under `docs/gh2-icon-design-system-checks/`: four generated recipes build native vectors; nine deliberately off-style inputs are rejected. The approved family remains byte-identical to the installed artwork.
