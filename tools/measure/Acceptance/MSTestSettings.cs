// Criterion.Check reads MEASURE_RESULTS_DIR and MEASURE_SEED from the process environment, and the framework self tests change
// them, so tests must not run in parallel.
[assembly: global::Microsoft.VisualStudio.TestTools.UnitTesting.DoNotParallelize]
