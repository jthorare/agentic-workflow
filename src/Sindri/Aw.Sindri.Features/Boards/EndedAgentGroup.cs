using System.Globalization;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Agents that ended together, and where each one stands.</summary>
/// <param name="Ended">All that ended.</param>
/// <param name="Agents">Each of them, in the order they ended.</param>
internal sealed record EndedAgentGroup(AgentsEndedTogether Ended, IReadOnlyList<EndedAgent> Agents)
{
    // the short words for the ones that the button leaves out
    private static readonly (EndedAgentState State, string One, string Many)[] _left =
    [
        (EndedAgentState.Done, "was on a finished card", "were on finished cards"),
        (EndedAgentState.OwnButton, "comes back only with Resume on its card", "come back only with Resume on their cards"),
        (EndedAgentState.Held, "waits until you release a message on its card", "wait until you release a message on their cards"),
        (EndedAgentState.Message, "comes back for a message that waits on its card", "come back for messages that wait on their cards"),
        (EndedAgentState.Works, "has an agent on its card again", "have an agent on their cards again"),
        (EndedAgentState.HandsOff, "is on a hands-off card", "are on hands-off cards"),
        (EndedAgentState.NoResume, "can't be resumed", "can't be resumed"),
        (EndedAgentState.TakenBack, "stays, because its message was taken back", "stay, because their messages were taken back"),
        (EndedAgentState.NoCard, "has no card on a board", "have no card on a board"),
    ];

    /// <summary>The agents the button brings back.</summary>
    internal IEnumerable<EndedAgent> Can => Agents.Where(static a => a.State == EndedAgentState.Can);

    /// <summary>The cards of the agents the button brings back.</summary>
    internal IReadOnlyList<BoardCardId> Cards => [.. Can.Select(static a => a.Card).OfType<BoardCardRow>().Select(static c => c.Id)];

    /// <summary>What to say of each agent that was asked and did not come back: its card, and why.</summary>
    internal IReadOnlyList<string> Failed =>
        [
            .. Agents.Where(static a => a.State == EndedAgentState.Failed)
                .Select(static a => (a.Card is { } card ? $"\u201c{card.Title}\u201d" : "An agent without a card") + " did not come back. " + a.Why),
        ];

    /// <summary>Why the others are not brought back, each with its number, such as "1 was on a finished card".</summary>
    internal IReadOnlyList<string> Staying =>
        [
            .. _left.Select(l => (l.One, l.Many, Count: Count(l.State))).Where(static l => l.Count > 0)
                .Select(static l => string.Create(CultureInfo.InvariantCulture, $"{l.Count} {(l.Count == 1 ? l.One : l.Many)}")),
        ];

    /// <summary>True while the button can do something, or what it did is not over.</summary>
    internal bool IsOpen => Has(EndedAgentState.Can) || Has(EndedAgentState.Coming) || Has(EndedAgentState.Failed);

    /// <summary>
    /// True while the person has something to read: also an agent that only a person can bring back. After a day only an agent that was asked and did not
    /// come back is left to say.
    /// </summary>
    internal bool IsShown(DateTimeOffset now) =>
        Has(EndedAgentState.Failed) || (now - Ended.At < AgentsEndedTogether.Day && (IsOpen || Has(EndedAgentState.OwnButton) || Has(EndedAgentState.Held)));

    /// <summary>How many of them stand there.</summary>
    internal int Count(EndedAgentState state) => Agents.Count(a => a.State == state);

    private bool Has(EndedAgentState state) => Agents.Any(a => a.State == state);
}
