using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's first agent needs before it starts (issue 6086): the agent on this computer, and the instructions it starts with.</summary>
internal sealed class CardFirstReadiness(IAgentCatalog catalog, IStartChecks checks, ICardMateBrief brief, IEnumerable<IUsageLimitReader> left, ILaunchSpend spend, IApprovedProfile profile, TimeProvider clock)
{
    private const string Switched = "switched";

    /// <summary>The same for an agent that takes over a card (issue 5696), or SND-WAKE-010 when a figure on this computer says that it is out of usage.</summary>
    internal async ValueTask<Result<(string Agent, string Brief)>> Successor(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var ready = await Instructions(card, message with { Source = Switched }, cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready;
        }

        if (UsedUpUntil(ready.Value.Agent) is not { } until)
        {
            return await Budget(AgentId.From(ready.Value.Agent), cancellationToken).ConfigureAwait(false) is { } refused ? refused : ready;
        }

        var name = CardAgents.Name(ready.Value.Agent);
        return SindriErrors.WakeOutOfUsage.With(string.Create(CultureInfo.InvariantCulture, $"{name} is out of usage until {until.UtcDateTime:yyyy-MM-dd HH:mm} UTC, so nothing was switched (fix: wait, or pick another agent)"));
    }

    // why: the launch refuses an agent past its daily budget, and by then the old agent is gone
    private async ValueTask<Error?> Budget(AgentId agent, CancellationToken cancellationToken)
    {
        var approved = await profile.Latest(cancellationToken).ConfigureAwait(false);
        var spent = approved.IsError ? approved.Error : await spend.Today(agent, cancellationToken).ConfigureAwait(false);
        return spent.IsError ? spent.Error : LaunchBudgets.Refusal(LaunchBudgets.Of(approved.Value?.Profile.Agents, agent, spent.Value), agent);
    }

    // why: a window with no reset time, or one that has started over, says nothing about now, and an agent without a figure is not refused
    internal DateTimeOffset? UsedUpUntil(string agent) =>
        left.Select(static r => r.Read())
            .Where(l => l.State == UsageLimitState.Ok && string.Equals(l.Provider, agent, StringComparison.Ordinal))
            .SelectMany(static l => l.Windows)
            .Where(w => w is { UsedPct: >= 100, ResetsAt: { } at } && at > clock.GetUtcNow())
            .Max(static w => w.ResetsAt);

    /// <summary>The agent and its instructions, or SND-WAKE-009.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message that starts the agent.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    internal async ValueTask<Result<(string Agent, string Brief)>> Instructions(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var chosen = message.Agent ?? CardAgents.Of(card.Card);
        var agent = catalog.Resolve(AgentId.From(chosen));
        var ready = agent is null ? null : await checks.Agent(agent, cancellationToken).ConfigureAwait(false);
        if (CardSeatChoices.Lacks(ready) is { } lacks)
        {
            return SindriErrors.WakeAgentUnavailable.With($"{CardAgents.Name(chosen)} is {lacks}, so nothing started (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        var found = await brief.For(card.Card.Id, new CardWakeCause(message.Source, message.EventKey, message.Payload), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : (chosen, found.Value.Instructions);
    }
}
