using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The agents Sindri offers for a start and the one a person picked: the one rule of the opened card's list and of the Add card form's (issues 6916 and 7014).</summary>
/// <param name="Offered">The agents, as served.</param>
/// <param name="Picked">The id a person picked, or null.</param>
internal sealed record AgentOffer(IReadOnlyList<CardSeatChoiceView> Offered, string? Picked)
{
    private const string FirstAgent = "claude-code";

    /// <summary>The person's pick, while it is still offered and can start; a start names it, so what the list shows is what starts.</summary>
    internal string? Named => Offered.Any(a => a.Missing is null && string.Equals(a.Id, Picked, StringComparison.Ordinal)) ? Picked : null;

    /// <summary>The lines of the list.</summary>
    internal IReadOnlyList<RailAgentChoice> Lines =>
        [.. Offered.Select(static a => new RailAgentChoice(a.Id, a.Missing is null ? a.Name : $"{a.Name} ({a.Missing})", a.Missing is null))];

    // what the list shows: the pick, else the marked line
    private string? ShownId => Named ?? Offered.FirstOrDefault(static a => a.Picked)?.Id;

    /// <summary>The line to show.</summary>
    /// <param name="lines">The list's own lines.</param>
    /// <returns>The line, or null when none is marked.</returns>
    internal RailAgentChoice? Shown(IEnumerable<RailAgentChoice> lines) => lines.FirstOrDefault(a => string.Equals(a.Id, ShownId, StringComparison.Ordinal));

    /// <summary>Whether a line the list hands over is a person's pick: not when the list lets go of its choice, nor when it writes back the line it was given.</summary>
    /// <param name="line">The line.</param>
    /// <returns>True for a pick.</returns>
    internal bool IsPick(RailAgentChoice? line) =>
        line is { Enabled: true } && (Picked is not null || !string.Equals(line.Id, ShownId, StringComparison.Ordinal));

    /// <summary>What to know about the shown agent before a start; empty for Claude Code that can start.</summary>
    /// <param name="shown">The shown line.</param>
    /// <returns>The sentence.</returns>
    internal static string Note(RailAgentChoice? shown) => shown switch
    {
        { Enabled: false } => Labels.RailAgentCannotStart,
        { } agent when !string.Equals(agent.Id, FirstAgent, StringComparison.Ordinal) => Labels.RailAgentInTerminal,
        _ => string.Empty,
    };
}
