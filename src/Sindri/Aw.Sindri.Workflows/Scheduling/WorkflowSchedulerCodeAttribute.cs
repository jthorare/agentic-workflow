namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>
/// Marks a type that runs on a workflow's scheduler although no workflow method calls it by name: the Temporal SDK calls it, or a delegate from another assembly does.
/// ARCH-WF-001 then checks it, and what it calls, as it checks a workflow. A helper that a workflow calls needs no marker.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
internal sealed class WorkflowSchedulerCodeAttribute : Attribute;
