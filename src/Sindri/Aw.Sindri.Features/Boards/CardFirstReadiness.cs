using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a card's first agent needs before it starts (issue 6086): the agent on this computer, its chosen model and effort, and the instructions it starts with.</summary>
internal sealed class CardFirstReadiness(IAgentCatalog catalog, IStartChecks checks, ICardMateBrief brief, IModelCatalog models, CardAgentUsage usage, AgentPicker picker)
{
    private const string Switched = "switched";

    /// <summary>The same for an agent that takes over a card (issue 5696), or SND-WAKE-010 when a figure on this computer says that it is out of usage.</summary>
    internal async ValueTask<Result<(string Agent, string Brief, string? Why)>> Successor(BoardCardDetail card, NewCardWake message, LaunchRow old, CancellationToken cancellationToken)
    {
        var ready = await Instructions(card, message with { Source = Switched }, cancellationToken, old).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready;
        }

        return await usage.Refusal(ready.Value.Agent, cancellationToken).ConfigureAwait(false) is { } refused ? refused : ready;
    }

    /// <summary>When a usage figure on this computer says <paramref name="agent"/> is out of usage, or null.</summary>
    internal DateTimeOffset? UsedUpUntil(string agent) => usage.UsedUpUntil(agent);

    /// <summary>The agent, its instructions and why an earlier one of the order was not taken; or SND-WAKE-009 / model / effort refusal.</summary>
    /// <param name="card">The card.</param>
    /// <param name="message">The message that starts the agent.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <param name="old">The replaced launch when switching on an existing seat, or null.</param>
    internal async ValueTask<Result<(string Agent, string Brief, string? Why)>> Instructions(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken, LaunchRow? old = null)
    {
        var resolved = await AgentOf(card, message, old, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var (chosen, why) = resolved.Value;
        var agent = catalog.Resolve(AgentId.From(chosen));
        var ready = agent is null ? null : await checks.Agent(agent, cancellationToken).ConfigureAwait(false);
        if (CardSeatChoices.Lacks(ready) is { } lacks)
        {
            return SindriErrors.WakeAgentUnavailable.With($"{CardAgents.Name(chosen)} is {lacks}, so nothing started (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        if (await InvalidChoice(agent!, chosen, message, old, cancellationToken).ConfigureAwait(false) is { } refused)   // why: Lacks(null) returned above
        {
            return refused;
        }

        var found = await brief.For(card.Card.Id, new CardWakeCause(message.Source, message.EventKey, message.Payload), cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : (chosen, found.Value.Instructions, why);
    }

    // why: refused here, before a switch closes the old agent; the launcher refuses the same
    private async ValueTask<Result<(string Agent, string? Why)>> AgentOf(BoardCardDetail card, NewCardWake message, LaunchRow? old, CancellationToken cancellationToken)
    {
        var named = message.Agent ?? old?.Target.Value ?? card.Card.Agent;
        if (named is null)
        {
            var first = await picker.First(cancellationToken).ConfigureAwait(false);
            return first.IsError ? SindriErrors.WakeAgentUnavailable.With(first.Error.Message) : (first.Value.Agent.Value, first.Value.Why);
        }

        var usable = await picker.Usable([AgentId.From(named)], cancellationToken).ConfigureAwait(false);
        if (usable.IsError)
        {
            return usable.Error;
        }

        return usable.Value.Count > 0
            ? (named, null)
            : SindriErrors.WakeAgentUnavailable.With($"{CardAgents.Name(named)} is {AgentUse.Outside}, so nothing started (fix: add {named} to {AgentUse.Key}, or pick another agent)");
    }

    // why: an unknown model, unreadable model list, or unsupported effort is refused before anything is closed or started
    private async ValueTask<Error?> InvalidChoice(AgentEntry agent, string chosen, NewCardWake message, LaunchRow? old, CancellationToken cancellationToken)
    {
        if (message.Model is null && message.Effort is null)
        {
            return null;
        }

        if (FormRefusal(agent, chosen, message) is { } unsupported)
        {
            return unsupported;
        }

        var listed = await models.ModelsOf(agent.Id, cancellationToken).ConfigureAwait(false);
        return InvalidModel(chosen, message.Model, listed)
            ?? (message.Effort is { } effort ? InvalidEffort(agent, chosen, message.Model ?? SeatModel(chosen, old), effort, listed) : null);
    }

    private static Error? FormRefusal(AgentEntry agent, string chosen, NewCardWake message)
    {
        if (message.Model is not null && agent.ModelForm == ModelForm.None)
        {
            return SindriErrors.LaunchFormUnsupported.With($"{CardAgents.Name(chosen)} can't take a chosen model, so nothing started (fix: leave model out)");
        }

        return message.Model is null && message.Effort is not null && !TakesEffort(agent.ModelForm)
            ? SindriErrors.WakeEffortUnknown.With($"{CardAgents.Name(chosen)} does not offer an effort choice, so nothing started (fix: leave effort out)")
            : null;
    }

    private static bool TakesEffort(ModelForm form) => form is ModelForm.ClaudeFlag or ModelForm.CodexFlag or ModelForm.Antigravity;

    private static string? SeatModel(string chosen, LaunchRow? old) =>
        old is not null && string.Equals(chosen, old.Target.Value, StringComparison.Ordinal) ? old.Model : null;

    private static Error? InvalidModel(string chosen, string? model, IReadOnlyList<ModelFacts> listed)
    {
        if (model is null)
        {
            return null;
        }

        if (listed.Count == 0)
        {
            return SindriErrors.ModelListUnavailable.With($"{CardAgents.Name(chosen)}'s model list couldn't be read, so nothing started (fix: try again, or leave model out)");
        }

        return listed.Any(m => string.Equals(m.Slug, model, StringComparison.Ordinal))
            ? null
            : SindriErrors.InvalidInput.With($"{CardAgents.Name(chosen)} does not offer model '{model}', so nothing started (fix: pick one of: {string.Join(", ", listed.Select(static m => m.Slug))})");
    }

    private static Error? InvalidEffort(AgentEntry agent, string chosen, string? model, string effort, IReadOnlyList<ModelFacts> listed)
    {
        if (!TakesEffort(agent.ModelForm))
        {
            return SindriErrors.WakeEffortUnknown.With($"{CardAgents.Name(chosen)} does not offer an effort choice, so nothing started (fix: leave effort out)");
        }

        var matched = model is null ? null : listed.FirstOrDefault(m => string.Equals(m.Slug, model, StringComparison.Ordinal));
        return matched is not null
            ? CheckModelEffort(chosen, matched, effort)
            : CheckAgentEffort(agent, chosen, effort, listed);
    }

    private static Error? CheckModelEffort(string chosen, ModelFacts matched, string effort)
    {
        if (matched.Efforts is not { Count: > 0 } offered)
        {
            return SindriErrors.WakeEffortUnknown.With($"{CardAgents.Name(chosen)}'s model '{matched.Slug}' does not offer an effort choice, so nothing started (fix: leave effort out)");
        }

        return offered.Contains(effort, StringComparer.Ordinal)
            ? null
            : SindriErrors.WakeEffortUnknown.With($"{CardAgents.Name(chosen)}'s model '{matched.Slug}' does not offer effort '{effort}', so nothing started (fix: pick one of: {string.Join(", ", offered)})");
    }

    private static Error? CheckAgentEffort(AgentEntry agent, string chosen, string effort, IReadOnlyList<ModelFacts> listed)
    {
        string[] fromModels = [.. listed.SelectMany(static m => m.Efforts ?? []).Distinct(StringComparer.Ordinal)];
        var offered = listed.Count > 0 ? fromModels : EffortLevels.ForForm(agent.ModelForm);
        if (offered.Count == 0)
        {
            return listed.Count == 0 && agent.ModelForm == ModelForm.CodexFlag
                ? SindriErrors.ModelListUnavailable.With($"{CardAgents.Name(chosen)}'s model list couldn't be read, so nothing started (fix: try again, or leave effort out)")
                : SindriErrors.WakeEffortUnknown.With($"{CardAgents.Name(chosen)} does not offer an effort choice, so nothing started (fix: leave effort out)");
        }

        return offered.Contains(effort, StringComparer.Ordinal)
            ? null
            : SindriErrors.WakeEffortUnknown.With($"{CardAgents.Name(chosen)} does not offer effort '{effort}', so nothing started (fix: pick one of: {string.Join(", ", offered)})");
    }
}
