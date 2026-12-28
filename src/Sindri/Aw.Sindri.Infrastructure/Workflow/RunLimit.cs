namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>A <see cref="WorkflowRunSql.MaxRuns"/> row.</summary>
/// <param name="Max">The spec's 'maxRuns', or null when it sets none.</param>
internal sealed record RunLimit(int? Max);
