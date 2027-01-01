namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>The fixtures' own copy of the marker in Aw.Sindri.Workflows, which is internal there: ARCH-WF-001 finds it by its name.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
internal sealed class WorkflowSchedulerCodeAttribute : Attribute;
