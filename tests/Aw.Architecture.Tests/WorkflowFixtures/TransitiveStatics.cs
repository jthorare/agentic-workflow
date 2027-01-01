#pragma warning disable RS0030 // why: this fixture plants the call ARCH-WF-001 must find in a static initializer; it is read as IL and never run

namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>A type a workflow only reads a field of: the first read runs its static initializer on the workflow scheduler (an ARCH-WF-001 fixture).</summary>
internal static class TransitiveStatics
{
    internal static readonly Guid Id = Guid.NewGuid();
}
