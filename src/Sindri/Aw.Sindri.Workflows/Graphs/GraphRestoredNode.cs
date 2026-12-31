using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

/// <summary>One step a re-run took from its source run (<see cref="GraphRunActivities.RestoredAsync"/>).</summary>
/// <param name="Node">The node id.</param>
/// <param name="Taken">The branches it took; empty for a step the source run skipped.</param>
/// <param name="Tokens">The tokens the copied rows of the step used (#4550), which the walk counts toward the run's budget; 0 in a history written before it.</param>
internal sealed record GraphRestoredNode(string Node, IReadOnlyList<string> Taken, long Tokens = 0);
