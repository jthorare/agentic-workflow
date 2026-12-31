namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The open set.</summary>
/// <param name="Runs">Each open run, session or job; empty when a restart would not wait.</param>
public sealed record GetOpenRunsResponse(IReadOnlyList<OpenRunLine> Runs);
