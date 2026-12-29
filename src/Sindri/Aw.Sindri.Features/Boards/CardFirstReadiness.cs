using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's first agent needs before it starts (issue 6086): the agent on this computer, its chosen model, and the instructions it starts with.</summary>
internal sealed class CardFirstReadiness(IAgentCatalog catalog, IStartChecks checks, ICardMateBrief brief, IModelCatalog models, CardAgentUsage usage)
{
    private const string Switched = "switched";

    /// <summary>The same for an agent that takes over a card (issue 5696), or SND-WAKE-010 when a figure on this computer says that it is out of usage.</summary>
    internal async ValueTask<Result<(string Agent, string Brief)>> Successor(BoardCardDetail card, NewCardWake message, string fallbackAgent, CancellationToken cancellationToken)
    {
        var ready = await Instructions(card, message with { Source = Switched }, cancellationToken, fallbackAgent).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready;
        }

        return await usage.Refusal(ready.Value.Agent, cancellationToken).ConfigureAwait(false) is { } refused ? refused : ready;
    }

    /// <summary>When a usage figure on this computer says <paramref name="agent"/> is out of usage, or null.</summary>
    internal DateTimeOffset? UsedUpUntil(string agent) => usage.UsedUpUntil(agent);

    /// <summary>The agent and its instructions, or SND-WAKE-009 / model refusal.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message that starts the agent.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <param name="fallbackAgent">The agent to keep when <paramref name="message"/> names only a model, or null.</param>
    internal async ValueTask<Result<(string Agent, string Brief)>> Instructions(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken, string? fallbackAgent = null)
    {
        var chosen = message.Agent ?? fallbackAgent ?? CardAgents.Of(card.Card);
        var agent = catalog.Resolve(AgentId.From(chosen));
        var ready = agent is null ? null : await checks.Agent(agent, cancellationToken).ConfigureAwait(false);
        if (CardSeatChoices.Lacks(ready) is { } lacks)
        {
            return SindriErrors.WakeAgentUnavailable.With($"{CardAgents.Name(chosen)} is {lacks}, so nothing started (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        if (message.Model is { } model && await InvalidModel(agent!, chosen, model, cancellationToken).ConfigureAwait(false) is { } refused)   // why: Lacks(null) returned above
        {
            return refused;
        }

        var found = await brief.For(card.Card.Id, new CardWakeCause(message.Source, message.EventKey, message.Payload), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : (chosen, found.Value.Instructions);
    }

    // why: an unknown model or an unreadable model list is refused before anything is closed or started
    private async ValueTask<Error?> InvalidModel(AgentEntry agent, string chosen, string model, CancellationToken cancellationToken)
    {
        if (agent.ModelForm == ModelForm.None)
        {
            return SindriErrors.LaunchFormUnsupported.With($"{CardAgents.Name(chosen)} can't take a chosen model, so nothing started (fix: leave model out)");
        }

        var listed = await models.ModelsOf(agent.Id, cancellationToken).ConfigureAwait(false);
        if (listed.Count == 0)
        {
            return SindriErrors.ModelListUnavailable.With($"{CardAgents.Name(chosen)}'s model list couldn't be read, so nothing started (fix: try again, or leave model out)");
        }

        return listed.Any(m => string.Equals(m.Slug, model, StringComparison.Ordinal))
            ? null
            : SindriErrors.InvalidInput.With($"{CardAgents.Name(chosen)} does not offer model '{model}', so nothing started (fix: pick one of: {string.Join(", ", listed.Select(static m => m.Slug))})");
    }
}
