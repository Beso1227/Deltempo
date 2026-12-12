// xunit.v3 moved parallelization control out of the Xunit namespace entirely: both
// CollectionBehaviorAttribute.DisableTestParallelization and .MaxParallelThreads are now
// obsolete (CS0619, fatal under TreatWarningsAsErrors). The replacement is
// Xunit.v3.ParallelizationAttribute.MaxThreads - note the Xunit.v3 namespace, verified
// against the xunit.v3 4.0.1 assembly metadata. MaxThreads = 0 preserves the original
// suite's serial execution exactly.
using Xunit;
using Xunit.v3;

[assembly: Parallelization(MaxThreads = 0)]

// Console capture is the test host's per-test output plumbing, NOT test
// infrastructure these suites may rely on: several classes redirect
// Console.Out to their own StringWriter, call CliRunner across real awaits,
// and restore the captured original in a finally. On net11.0 the host's
// capture writer is re-installed around async continuations and disposed at
// teardown, which (a) steals post-await output from the test's writer and
// (b) leaves Console.Out pointing at a disposed StringWriter for the next
// test (ObjectDisposedException in CliRunner). Each class passes alone and
// fails only in combination. Disable host capture assembly-wide so the
// suites' own SetOut/restore pattern is authoritative again.
[assembly: CaptureConsole(CaptureError = false, CaptureOut = false)]
