using Xunit;

// Dear ImGui keeps its current context in a process-wide global, so tests that run frames
// must not run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
