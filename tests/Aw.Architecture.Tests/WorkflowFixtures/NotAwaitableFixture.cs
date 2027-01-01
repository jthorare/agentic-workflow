namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>A type with a ConfigureAwait of its own that has nothing to do with awaiting (an ARCH-WF-001 fixture).</summary>
internal static class NotAwaitableFixture
{
    internal static bool ConfigureAwait(bool value) => value;
}
