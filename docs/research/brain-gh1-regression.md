# Brain and reaction–diffusion regression checks for GH1

Historical test design for the 01 slime and ants example and related fixtures. These are acceptance targets for those inputs. The numeric values depend on the fixture and are not universal defaults. The original host fixtures and capture files are outside this source distribution.

For a new run record the build, definition hash, grid, starting state and clocks. Mark missing fixtures as untested. Have a second reviewer replay the numerical checks and verify that the transfer detector catches deliberate reads. Record results separately for each run.

| ID | Check | Historical target |
|---|---|---|
| P0 | Right build, right graph | 7 N5 files identified, 0 altered originals, 0 N4 changes, 0 missing types |
| P1 | Cold startup and shutdown | 3 consecutive cold processes x 360 pairs, 0 fallbacks, 0 crashes, 3 clean exits |
| P2 | Find the time cost | 4 modes x 2 runs x 120 ticks, 20 warm-up, investigate >15% regression or >100 ms gaps |
| P3 | Current installation requalification | Installed 01 has both effects and an independently replayed capture with matching hashes |
| B0 | Identity and archive | 2 setups, saved ports and target correct, 0 unknown objects |
| B1 | Food arithmetic | 299 cells, 4-cell totals 408/820/1228/1640/2048, tail 298, no wrap or collateral writes |
| B2 | Uptake, Trigger and previews | Same ant 102 to 0 stock and 0 to 1 carrying, zero-gain control, 40 paired ticks per grid |
| F1 | Four graph variants | 4 variants x 40 paired steps, both real effects, valid no-recipe case |
| F2 | Effect on movement | 4 multipliers .5/.875/1.25/2, both movement paths, no compounding, authored speed restored |
| F3 | Which tick won? | 4 orderings, first stock 102 not 92, first multiplier .875 not .725 |
| F4 | Rejected inputs | Each invalid input rejects before dispatch, 0 advances, valid recovery |
| F5 | Reopen and ownership | 10 lifecycle cycles, 0 resource growth, 2 independent solvers |
| C1 | Formula and history | 6 presets, 20 scalar edits with 0 compiles/resets, history delays 1/10/32 for 40 ticks |
| C2 | Operations and ownership | 51 standard modes plus multiplier, signed Food carry, independent Food source |
| C3 | Clock, limits and failure | 20 pulses give 20 ticks, 5 held resets initialize once, unequal 7/12 caps stop at 7 |
| C4 | Select the right instance | 3 setups including duplicate names select by ID, 2 legacy demos reach iteration 2 or later |
| C5 | Atomic step | Bad second recipe changes 0 cells or counters, mid-step fault publishes 0 mixed results |
| C6 | Optional maps | 0/1/2/0 channels and 0/360000/720000/0 logical bytes, connected maps change behavior |
| D1 | A usable definition | 7 RD types inside N5, 0 Brain nodes, 2 runs x 100 ticks after reset |
| D2 | Independent whole-grid calculation | All cells in both fields, max abs error <=1e-5 step 1 and <=1e-4 through step 20 |
| D3 | Edges and invalid settings | Both boundaries pass, sum drift <=1e-5, invalid inputs dispatch 0 steps |
| D4 | Demand and indexing | 4 indexed probes match, 0 reads with Request off or cached, no full-grid read for 1 cell |
| R1 | RD steers slime | 2 owners with no ants, measured old-B multiplier .875 vs .884375, disconnect restores speed |
| R2 | Slime changes RD | 2 feed rates .04/.06, both field results match, remove override restores base |
| R3 | Prove feedback returns | 4 directions and 4 orderings, 3+ causal ticks, 100 live pairs, independent reset |
| R4 | Three owners, one snapshot | 3 owners x 100 ticks, 36 permutations, real threshold crossing, .27 staged B and .875 speed |
| G1 | Trace the right work | 2+ accepted ticks per integrated trace with a verified buffer swap |
| G2 | Follow every byte | 0 simulation field CPU read bytes and 0 re-upload bytes per measured clean tick |
| G3 | Prove the detector works | Positive controls 360000 bytes at 300x300 and 65536 at 128x128, extraction detected |
| G4 | Compare cost fairly | Matched cost runs per mode, 20 warm-up and 100 measured, median and p95 |

## Timing and numerical checks

Run `python -B tools/benchmarks/test_timing_summary.py` from the repository root. For a real JSON report containing a ticks array, run `python -B tools/benchmarks/timing_summary.py report.json`. Use `--legacy` for the older clock fields. The default window discards 20 warm-up ticks and measures 100. The synthetic test checks both formats, invalid inputs and overwrite prevention.

See [offline checks](../../tools/benchmarks/README.md) for the CPU Gray–Scott reference and synthetic Brain report checks. Host tests are still required for field ownership, actual GPU transfers and startup behavior.
