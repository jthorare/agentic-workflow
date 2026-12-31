using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>One card transition or explicit action evaluated against board column bindings (issue 5248).</summary>
/// <param name="Card">The card id.</param>
/// <param name="ExpectedVersion">Card version observed at the transition (guards against rapid moves).</param>
/// <param name="Event">Transition event ('enter', 'exit' or 'action').</param>
/// <param name="FromColumn">Prior column before a move, or null.</param>
/// <param name="ToColumn">New column after a move, or card's column for an action.</param>
/// <param name="ActionName">Explicit action name when Event is 'action', or null.</param>
/// <param name="OriginBinding">Originating binding id when caused by a binding outcome (prevents self-trigger loops).</param>
/// <param name="RetryAttempt">0 for initial dispatch; &gt; 0 for explicit owner retry.</param>
public sealed record BoardBindingTransition(
    BoardCardId Card,
    long ExpectedVersion,
    string Event,
    string? FromColumn,
    string? ToColumn,
    string? ActionName = null,
    BoardBindingId? OriginBinding = null,
    int RetryAttempt = 0)
{
    /// <summary>True for a move Sindri made itself that sends the column's skill and starts no workflow.</summary>
    public bool SkillsOnly { get; init; }
}
