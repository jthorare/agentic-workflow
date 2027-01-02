using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Mate;

/// <summary>Which agent and model the Mate runs on (issue 5696): the ones a person picked, else the first of the agreed order that can start here and has usage left.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateAgents(IAgentCatalog catalog, IStartChecks checks, IModelCatalog models, IApprovedProfile profile, MateUsage usage, TimeProvider clock)
{
    // the agreed order: Antigravity, Claude Opus, Codex Astra. Cursor isn't in it
    private static readonly string[] _order = [MateModels.Antigravity, MateModels.Claude, MateModels.Codex];

    /// <summary>The shared clock for Mate start and switch timing.</summary>
    internal TimeProvider Clock { get; } = clock;

    /// <summary>Reads what is known of <paramref name="agent"/>'s remaining usage.</summary>
    internal (bool Out, DateTimeOffset? Until) UsageOf(AgentId agent) => usage.Read(agent);

    /// <summary>What a start with no named agent runs on: the agent whose conversation is resumed, the one a person picked before, or the first of the order.</summary>
    /// <param name="resume">The record whose conversation is resumed, or null for a new conversation.</param>
    /// <param name="last">The saved record, or null.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The choice; null when no agent of the order can start, so the profile's agent is tried.</returns>
    internal async ValueTask<MateChoice?> ForStart(MateRecord? resume, MateRecord? last, CancellationToken cancellationToken)
    {
        var kept = resume?.Agent is not null ? resume : last is { Picked: true, Agent: not null } ? last : null;
        if (kept?.Agent is not { } agent)
        {
            return await First(last, leaving: null, cancellationToken).ConfigureAwait(false);
        }

        var model = IsAntigravity(agent) ? await SavedModel(agent, kept, cancellationToken).ConfigureAwait(false) : kept.Model;
        return new MateChoice(agent, model, kept.Effort, kept.Picked);
    }

    // Older starts saved an automatic Neon id. Let agy pick its default unless the owner chose a model.
    private async ValueTask<string?> SavedModel(AgentId agent, MateRecord kept, CancellationToken cancellationToken)
    {
        if (!kept.Picked)
        {
            return catalog.Resolve(agent) is { } entry ? await Model(entry, cancellationToken).ConfigureAwait(false) : null;
        }

        if (kept.Model is not { } model)
        {
            return null;
        }

        // An empty list is a read that failed, not a delisted model: keep the pick.
        var listed = await models.ModelsOf(agent, cancellationToken).ConfigureAwait(false);
        return listed.Count == 0 || Listed(model, listed) ? model : null;
    }

    private static bool IsAntigravity(AgentId agent) => string.Equals(agent.Value, MateModels.Antigravity, StringComparison.Ordinal);

    /// <summary>The first agent of the order that can start here, has usage left and is not left out in the record.</summary>
    /// <param name="record">The record, or null.</param>
    /// <param name="leaving">The agent the Mate leaves, or null.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The agent on its own family's model; null when there is none.</returns>
    internal async ValueTask<MateChoice?> First(MateRecord? record, AgentId? leaving, CancellationToken cancellationToken)
    {
        foreach (var name in _order)
        {
            var agent = AgentId.From(name);
            var isOut = record?.Out is { } known && known.TryGetValue(name, out var until) && until > Clock.GetUtcNow();
            if (agent == leaving || isOut || usage.Read(agent).Out || catalog.Resolve(agent) is not { } entry
                || Lacks(await checks.Agent(entry, cancellationToken).ConfigureAwait(false)) is not null)
            {
                continue;
            }

            return new MateChoice(agent, await Model(entry, cancellationToken).ConfigureAwait(false));
        }

        return null;
    }

    /// <summary>Checks what a person asks the Mate to switch to.</summary>
    /// <param name="request">The request. Without an agent, a model or an effort counts for the agent that is the Mate now, and nothing at all means the next one of the order.</param>
    /// <param name="record">The record, or null.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    /// <returns>The choice; SND-WAKE-009, SND-WAKE-010, SND-WAKE-015 or an invalid input, and then nothing was changed.</returns>
    internal async ValueTask<Result<MateChoice>> Check(SwitchMateRequest request, MateRecord? record, CancellationToken cancellationToken)
    {
        if (request is { Provider: null, Model: null, Effort: null })
        {
            return await First(record, record?.Agent, cancellationToken).ConfigureAwait(false) is { } next
                ? next with { Picked = true }
                : SindriErrors.WakeAgentUnavailable.With("No other agent can go on as the Mate: each one is not installed, not signed in or out of usage");
        }

        if ((request.Provider ?? record?.Agent?.Value) is not { } name || !_order.Contains(name, StringComparer.Ordinal))
        {
            return SindriErrors.RequestInvalid.With($"the Mate runs on {string.Join(", ", _order)}; nothing was changed (fix: name one of them as 'provider')");
        }

        var agent = AgentId.From(name);
        return await CanStart(agent, cancellationToken).ConfigureAwait(false) is { } refused
            ? refused
            : await On(agent, request, record, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the profile lets Sindri change the agent at a usage limit. A profile that can't be read may be the one that turned it off.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True without 'workflow.agent.switchOnLimit: off'.</returns>
    internal async ValueTask<bool> MaySwitch(CancellationToken cancellationToken)
    {
        var latest = await profile.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsSuccess && !string.Equals(latest.Value?.Profile.Workflow?.Agent?.SwitchOnLimit, WorkflowAgentSettings.Off, StringComparison.Ordinal);
    }

    private async ValueTask<Error?> CanStart(AgentId agent, CancellationToken cancellationToken)
    {
        var entry = catalog.Resolve(agent);
        var ready = entry is null ? null : await checks.Agent(entry, cancellationToken).ConfigureAwait(false);
        if (Lacks(ready) is { } lacks)
        {
            return SindriErrors.WakeAgentUnavailable.With($"{MateWords.AgentName(agent.Value)} is {lacks}, so the Mate stays as it is (fix: {ready?.SignInCommand ?? "install it, or pick another agent"})");
        }

        return usage.Read(agent) is { Out: true } spent
            ? SindriErrors.WakeOutOfUsage.With($"{MateWords.AgentName(agent.Value)} is out of usage{MateWords.Until(spent.Until, Clock)}, so the Mate stays as it is")
            : null;
    }

    private async ValueTask<Result<MateChoice>> On(AgentId agent, SwitchMateRequest request, MateRecord? record, CancellationToken cancellationToken)
    {
        var listed = await models.ModelsOf(agent, cancellationToken).ConfigureAwait(false);
        if (request.Model is { } asked && !CanRequest(agent, asked, listed))
        {
            return SindriErrors.RequestInvalid.With($"{MateWords.AgentName(agent.Value)} doesn't list that model; nothing was changed (fix: take one of GET /sindri/agent-choices)");
        }

        var kept = record?.Agent == agent ? record : null;
        var model = await ResolveModel(agent, request, kept, cancellationToken).ConfigureAwait(false);
        if (request.Effort is not { } effort)
        {
            return new MateChoice(agent, model, request.Model is null ? kept?.Effort : null, Picked: true);
        }

        return MateModels.WithEffort(agent, model, effort, listed) is { } started
            ? new MateChoice(agent, started.Model, started.Effort, Picked: true)
            : SindriErrors.WakeEffortUnknown.With($"{MateWords.AgentName(agent.Value)} has no such effort for {model ?? "its default model"}; nothing was changed");
    }

    private async ValueTask<string?> ResolveModel(AgentId agent, SwitchMateRequest request, MateRecord? kept, CancellationToken cancellationToken)
    {
        // The drawer sends the provider alone when the owner chooses its default.
        if (IsAntigravity(agent) && request is { Provider: not null, Model: null, Effort: null })
        {
            return null;
        }

        if ((request.Model ?? kept?.Model) is { } chosen)
        {
            return chosen;
        }

        return (kept is null || request.Effort is not null) && catalog.Resolve(agent) is { } entry
            ? await Model(entry, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private static string? Lacks(AgentReadiness? ready) => ready switch
    {
        { Installed: true, SignedIn: true } => null,
        { Installed: true } => "not signed in",
        _ => "not installed",
    };

    private static bool Listed(string model, IReadOnlyList<ModelFacts> listed) =>
        listed.Any(m => string.Equals(m.Slug, model, StringComparison.Ordinal));

    private static bool CanRequest(AgentId agent, string model, IReadOnlyList<ModelFacts> listed) => listed.Count > 0 || IsAntigravity(agent)
        ? Listed(model, listed)
        : model.Length is > 0 and <= 100 && model[0] != '-' && model.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '/' or '[' or ']');

    // the profile's pin first, then the agent's family; none for an entry whose command takes no model
    private async ValueTask<string?> Model(AgentEntry entry, CancellationToken cancellationToken)
    {
        if (entry.ModelForm == ModelForm.None)
        {
            return null;
        }

        var pinned = await Pin(entry.Id, cancellationToken).ConfigureAwait(false);
        if (IsAntigravity(entry.Id))
        {
            return pinned is not null && Listed(pinned, await models.ModelsOf(entry.Id, cancellationToken).ConfigureAwait(false)) ? pinned : null;
        }

        return pinned ?? MateModels.Of(entry.Id, await models.ModelsOf(entry.Id, cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<string?> Pin(AgentId agent, CancellationToken cancellationToken)
    {
        var latest = await profile.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsSuccess && latest.Value?.Profile.Workflow?.Agent?.Pin is { } pins && pins.TryGetValue(agent.Value, out var pinned)
            ? pinned : null;
    }
}
