using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's first agent needs before it starts (issue 6086): the agent on this computer, and the instructions it starts with.</summary>
internal sealed class CardFirstReadiness(IAgentCatalog catalog, IStartChecks checks, ICardMateBrief brief)
{
    private static readonly string[] _offered = [CardAgents.Claude, "codex", "antigravity"];

    /// <summary>The agents a person can choose for the card, and why one of them can't be picked on this computer.</summary>
    internal async ValueTask<IReadOnlyList<CardSeatChoice>> Choices(BoardCardRow card, CancellationToken cancellationToken)
    {
        var picked = CardAgents.Of(card);
        var choices = new List<CardSeatChoice>(_offered.Length);
        foreach (var id in _offered)
        {
            var ready = await Check(id, cancellationToken).ConfigureAwait(false);
            choices.Add(new CardSeatChoice(AgentId.From(id), CardAgents.Name(id), string.Equals(id, picked, StringComparison.Ordinal), Lacks(ready)));
        }

        return choices;
    }

    private async ValueTask<AgentReadiness?> Check(string id, CancellationToken cancellationToken) =>
        catalog.Resolve(AgentId.From(id)) is { } agent ? await checks.Agent(agent, cancellationToken).ConfigureAwait(false) : null;

    private static string? Lacks(AgentReadiness? ready) => ready switch
    {
        { Installed: true, SignedIn: true } => null,
        { Installed: true } => "not signed in",
        _ => "not installed",
    };

    /// <summary>The agent and its instructions, or SND-WAKE-009.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message that starts the agent.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    internal async ValueTask<Result<(string Agent, string Brief)>> Instructions(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var chosen = message.Agent ?? CardAgents.Of(card.Card);
        var ready = await Check(chosen, cancellationToken).ConfigureAwait(false);
        if (Lacks(ready) is { } lacks)
        {
            return SindriErrors.WakeAgentUnavailable.With($"{CardAgents.Name(chosen)} is {lacks}, so nothing started (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        var found = await brief.For(card.Card.Id, new CardWakeCause(message.Source, message.EventKey, message.Payload), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : (chosen, found.Value.Instructions);
    }
}
