# GH2 icon typography standard

Established 2026-12-02 after the user requested one consistent font for all icon letters and numbers.

- **Typeface: Consolas Bold.** Use the actual installed static `consolab.ttf` face, not manually drawn approximations or substituted fonts.
- Point markers are geometric symbols: two equal-length perpendicular strokes rotated 45 degrees. They are not letter X glyphs. Attractor horseshoes are magnets, not C glyphs. This clarification supersedes the earlier X/C interpretation; actual N/i and other letters/numerals still use this font.
- All letter/numeral marks use this same face and weight in Normal, Organic and Revised styles. Style differences belong to the carrier/symbol artwork; letterforms do not deform between styles.
- Bake glyphs into vector paths. Finished GH2 icons must not require a font to be installed at runtime.
- Scale uniformly to the intended glyph box; do not stretch, skew or alter glyph proportions. Use a consistent cap-height system for comparable labels, with larger optical sizes for external index markers when needed for 24 px legibility.
- Preserve semantic GH2 colours and carrier geometry. A separate light clearance outline may separate a glyph from grid lines; it does not replace the font's own shape.
- Before accepting each new glyph, inspect the native result at 24 px on both backgrounds. Preserve counters in letters/numbers that contain them. The current native checks cover N/X/i; the numeral row is a font-outline specimen, not a new numbered component.

## Owning source

`docs/gh2-icon-typography-v14/Export-Glyphs.ps1` verifies the font family/style, records the source font hash, and extracts the 62 Latin letter/digit outlines into `font-glyphs.json`. `apply-typography.cjs` uses those outlines for current component marks with uniform scaling. Extend the shared character export when a new character is needed; do not redraw it by hand.

`typography-check.json` records font identity, current marks and preserved carriers. Component-native checks and the specimen are in the same directory. The active second-batch review resolves these typography assets over the previous hand-authored marks. Original GH1 references and historical design stages remain unchanged.
