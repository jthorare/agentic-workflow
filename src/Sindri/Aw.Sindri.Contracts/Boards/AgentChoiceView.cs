namespace Aw.Sindri.Contracts.Boards;

/// <summary>One agent a person can pick.</summary>
/// <param name="Id">The wire id, such as 'claude-code'.</param>
/// <param name="Name">Its name.</param>
/// <param name="CanStart">Whether it can start on Sindri's computer.</param>
/// <param name="Why">Why it can't start, or null.</param>
/// <param name="Models">Its models, in the order to show them.</param>
/// <param name="ModelsProblem">Why there are no models, or null.</param>
public sealed record AgentChoiceView(
    string Id = "",
    string Name = "",
    bool CanStart = false,
    string? Why = null,
    IReadOnlyList<AgentChoiceModelView>? Models = null,
    string? ModelsProblem = null);
