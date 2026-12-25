# Grasshopper 1 validation summary

These results describe the internal 5.0.0-preview.1 build on Windows with Rhino 9 SR3. A rebuild may have different assembly hashes. The comparison covers the D5 Studio Opaque and Luminous Honey 128 Translucent modes, both visually approved for this build.

## Opening documents

Two simulation definitions each passed three cold Explorer launches and three fresh File → Open trials. All 12 ran for at least 60 seconds after first draw, advanced ten paired steps and exited normally. No correlated fault was observed. The earlier crash's cause remains unknown.

## Renderer measurements

Two 1920 × 1080 suites covered early and mature growth and wide and close orbit. Independent recalculation covered 608 within-pass intervals. Repeat wide-orbit medians were 354.53 ms opaque and 541.48 ms translucent. Every case exceeded the historical median and p95 by over 10% in both suites. The earlier harness differed, so the cause is unresolved. These are diagnostic intervals, not a general frame-rate guarantee. Performance and release qualification remain open.

## Rechecking a build

Follow the [source build instructions](README.md) and [renderer checks](preview/README.md). Record the loaded assembly identities, display mode, device, viewport and driver. Test document opening separately from renderer timing. The experimental GH2 adapter is outside this assessment.
