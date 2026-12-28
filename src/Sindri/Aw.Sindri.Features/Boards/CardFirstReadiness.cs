using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's first agent needs before it starts (issue 6086): the agent on this computer, and the instructions it starts with.</summary>
internal sealed class CardFirstReadiness(IAgentCatalog catalog, IStartChecks checks, ICardMateBrief brief)
{
    /// <summary>The agent and its instructions, or SND-WAKE-009.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message that starts the agent.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    internal async ValueTask<Result<(string Agent, string Brief)>> Instructions(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var chosen = message.Agent ?? CardAgents.Of(card.Card);
        var agent = catalog.Resolve(AgentId.From(chosen));
        var ready = agent is null ? null : await checks.Agent(agent, cancellationToken).ConfigureAwait(false);
        if (ready is not { Installed: true, SignedIn: true })
        {
            var lacks = ready is { Installed: true } ? "not signed in" : "not installed";
            return SindriErrors.WakeAgentUnavailable.With($"{CardAgents.Name(chosen)} is {lacks}, so nothing started (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        var found = await brief.For(card.Card.Id, new CardWakeCause(message.Source, message.EventKey, message.Payload), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : (chosen, found.Value.Instructions);
    }
}
