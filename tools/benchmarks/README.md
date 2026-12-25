# Nuclei 5 offline checks

Run these commands from the repository root with Python 3.11 or newer. These checks do not install software or start Rhino.

~~~sh
python -B tools/benchmarks/test_oracle_smoke.py
python -B tools/benchmarks/gray_scott_oracle.py --nx 23 --ny 13 --ticks 20
python -B tools/SlimeAntInteractive/check_brain_report.py --self-test
python -B tools/benchmarks/check_renderer_table.py
~~~

The Gray–Scott reference computes double-precision CPU predictions. Use --help for optional comparison inputs. The spatial expansion option requires NumPy. The Brain checker tests its own acceptance rules using synthetic reports. Neither test runs the GPU solver.

The table checker verifies summary counts and value ranges against the historical [renderer results](../../docs/performance/v5/README.md). Original captures and private profiling infrastructure are excluded. Use a fresh Rhino run to measure a new build.
