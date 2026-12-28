using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's first agent needs before it starts (issue 6086): the agent on this computer, and the instructions it starts with.</summary>
internal sealed class CardFirstReadiness(IAgentCatalog catalog, IStartChecks checks, ICardMateBrief brief, AgentPicker picker)
{
    /// <summary>The agent, its instructions and why an earlier one of the order was not taken; or SND-WAKE-009.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message that starts the agent.</param>
    /// <param name="kept">The agent of the card's lost conversation, or null.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    internal async ValueTask<Result<(string Agent, string Brief, string? Why)>> Instructions(BoardCardDetail card, NewCardWake message, string? kept, CancellationToken cancellationToken)
    {
        var chosen = await Choose(message.Agent ?? card.Card.Agent ?? OfSkill(message) ?? kept, cancellationToken).ConfigureAwait(false);
        if (chosen.IsError)
        {
            return chosen.Error;
        }

        var (agent, why) = chosen.Value;
        var ready = catalog.Resolve(agent) is { } entry ? await checks.Agent(entry, cancellationToken).ConfigureAwait(false) : null;
        if (CardSeatChoices.Lacks(ready) is { } lacks)
        {
            return SindriErrors.WakeAgentUnavailable.With($"{AgentOrder.Name(agent)} is {lacks}, so nothing started (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        var found = await brief.For(card.Card.Id, new CardWakeCause(message.Source, message.EventKey, message.Payload), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : (agent.Value, found.Value.Instructions, why);
    }

    // why: only Claude Code runs a column's skill line, so the order never gives such a line to another agent
    private static string? OfSkill(NewCardWake message) => string.Equals(message.Source, CardColumnLines.Source, StringComparison.Ordinal) ? CardAgents.Claude : null;

    private async ValueTask<Result<(AgentId Agent, string? Why)>> Choose(string? named, CancellationToken cancellationToken)
    {
        if (named is null)
        {
            var pick = await picker.First(cancellationToken).ConfigureAwait(false);
            return pick.IsError ? SindriErrors.WakeAgentUnavailable.With(pick.Error.Message) : (pick.Value.Agent, pick.Value.Why);
        }

        var agent = AgentId.From(named);
        var usable = await picker.Usable([agent], cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        return usable.Value.Count > 0
            ? (agent, null)
            : SindriErrors.WakeAgentUnavailable.With($"{AgentOrder.Name(agent)} is {AgentUse.Outside}, so nothing started (fix: add {named} to {AgentUse.Key}, or pick another agent)");
    }
}
