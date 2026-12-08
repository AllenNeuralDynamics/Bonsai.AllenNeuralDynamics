using Xunit;

// Dear ImGui keeps its current context in a process-wide global.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
