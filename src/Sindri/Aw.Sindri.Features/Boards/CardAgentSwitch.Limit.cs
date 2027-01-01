using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <content>Automatic usage-limit handover for a card's own agent (issue 5696, PR 24).</content>
internal sealed partial class CardAgentSwitch
{
    private const int MaxChainHops = 16;

    // agreed order: Gemini Neon -> Claude Opus -> Codex Astra
    private static readonly string[] _order = ["antigravity", CardAgents.Claude, "codex"];

    private async ValueTask<Result<Unit>> LimitPass(CardSwitchAuto ctx, CancellationToken cancellationToken)
    {
        var listed = await ctx.Views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var outcome = Results.Success(Unit.Value);
        foreach (var row in listed.Value.Where(r => r.StartedProcess && string.IsNullOrEmpty(r.Step.Run) && !ResumeChain.OfAStep(r, listed.Value)))
        {
            var one = await LimitCandidate(ctx, row, cancellationToken).ConfigureAwait(false);
            outcome = outcome.IsError ? outcome : one;
        }

        return outcome;
    }

    // why: skip non-card sessions and already-handled launches before touching tmux or rollout files
    private async ValueTask<Result<Unit>> LimitCandidate(CardSwitchAuto ctx, LaunchRow row, CancellationToken cancellationToken)
    {
        if (!row.Live && row.Ended is not { Reason: SessionEndReason.Limit, Kind: null })
        {
            return Unit.Value;
        }

        var read = await ReadRequest(ctx, row.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card: { } card } request)
        {
            return read.IsError ? read.Error : Unit.Value;
        }

        var noteId = LimitNoteId(row.Id);
        var noted = await AlreadyNoted(ctx, card, noteId, cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value || !await IsLimited(ctx, row, cancellationToken).ConfigureAwait(false))
        {
            return noted.IsError ? noted.Error : Unit.Value;
        }

        return await UnderLock(ctx, card, detail => LimitLocked(ctx, detail, (row, request), noteId, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<bool> IsLimited(CardSwitchAuto ctx, LaunchRow row, CancellationToken cancellationToken) =>
        !row.Live
            ? row.Ended is { Reason: SessionEndReason.Limit, Kind: null }
            : !ctx.Files.TakenOver(row.Id) && (ctx.Files.TurnLimitAt(row.Id) is not null || CodexLimited(ctx, row) || await ProxyLimited(ctx, row, cancellationToken).ConfigureAwait(false));

    private static bool CodexLimited(CardSwitchAuto ctx, LaunchRow row) =>
        ctx.Codex is not null && string.Equals(row.Target.Value, "codex", StringComparison.Ordinal)
        && (row.Folder ?? ctx.Files.SessionNote(row.Id)?.Worktree) is { } folder && ctx.Codex.Stopped(folder, row.OutcomeAt ?? row.RequestedAt);

    private static async ValueTask<bool> ProxyLimited(CardSwitchAuto ctx, LaunchRow row, CancellationToken cancellationToken) =>
        ctx.Terminal is not null && !ctx.Files.ToolRunning(row.Id)
        && (ctx.Files.TurnFailedAt(row.Id) is not null || string.Equals(row.Target.Value, CardAgents.Claude, StringComparison.Ordinal))
        && LaunchLimitText.IsProxyLimit(await ctx.Terminal.Tail(row.Id, cancellationToken).ConfigureAwait(false));

    private async ValueTask<Result<Unit>> LimitLocked(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Row, ItemOpenRequested Request) at, string noteId, CancellationToken cancellationToken)
    {
        var noted = await AlreadyNoted(ctx, card.Card.Id, noteId, cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value)
        {
            return noted.IsError ? noted.Error : Unit.Value;
        }

        var idle = await IdleForCard(ctx, card, at.Row, ignore: null, cancellationToken).ConfigureAwait(false);
        if (idle.IsError || !idle.Value)
        {
            return idle.IsError ? idle.Error : Unit.Value;
        }

        var setting = await SwitchSetting(ctx, cancellationToken).ConfigureAwait(false);
        if (setting.IsError || !setting.Value)
        {
            return setting.IsError ? setting.Error : await LimitOff(ctx, card.Card.Id, at.Row, noteId, cancellationToken).ConfigureAwait(false);
        }

        return await AutoSwitch(ctx, card, (at.Row, at.Request, at.Row.Id, Failed: null), noteId, cancellationToken).ConfigureAwait(false);
    }

    // why: when an automatic limit handover fails to start, advance to the next untried agent in the same worktree instead of resuming the exhausted one
    private async ValueTask<Result<Unit>> AdvanceFailedLimit(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Failed, LaunchRow Limited) at, string noteId, CancellationToken cancellationToken)
    {
        var req = await ReadRequest(ctx, at.Limited.Id, cancellationToken).ConfigureAwait(false);
        return req.IsError || req.Value is null
            ? (req.IsError ? req.Error : Unit.Value)
            : await AutoSwitch(ctx, card, (at.Limited, req.Value, at.Failed.Id, at.Failed), noteId, cancellationToken).ConfigureAwait(false);
    }

    // why: a profile that can't be read may be the one that turned the switch off
    private static async ValueTask<Result<bool>> SwitchSetting(CardSwitchAuto ctx, CancellationToken cancellationToken)
    {
        var latest = await ctx.Profile.Latest(cancellationToken).ConfigureAwait(false);
        return latest.IsError
            ? latest.Error
            : !string.Equals(latest.Value?.Profile.Workflow?.Agent?.SwitchOnLimit, WorkflowAgentSettings.Off, StringComparison.Ordinal);
    }

    private static ValueTask<Result<Unit>> LimitOff(CardSwitchAuto ctx, BoardCardId card, LaunchRow row, string noteId, CancellationToken cancellationToken)
    {
        var name = CardAgents.Name(row.Target.Value);
        var reset = ResetClause(ctx.Readiness.UsedUpUntil(row.Target.Value));
        return WriteNote(ctx, (card, noteId, row.Id.Value, $"{name} hit its usage limit{reset}. Automatic switch is off, so no other agent started."), cancellationToken);
    }

    private async ValueTask<Result<Unit>> AutoSwitch(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Row, ItemOpenRequested Request, LaunchId KeyLaunch, LaunchRow? Failed) at, string noteId, CancellationToken cancellationToken)
    {
        var place = await takeovers.Of(at.Row.Id, card.Card.Id, at.Row.Item, cancellationToken).ConfigureAwait(false);
        if (place.IsError)
        {
            var text = $"{CardAgents.Name(at.Row.Target.Value)} hit its usage limit, and no other agent could take over: {CleanReason(place.Error.Message, place.Error.Code)}.";
            return await WriteNote(ctx, (card.Card.Id, noteId, at.KeyLaunch.Value, text), cancellationToken).ConfigureAwait(false);
        }

        var tried = await TriedChain(ctx, card, at.Row, at.Request, cancellationToken).ConfigureAwait(false);
        var picked = tried.IsError ? tried.Error : await PickNext(card, at.Row, at.KeyLaunch, tried.Value, cancellationToken).ConfigureAwait(false);
        if (picked.IsError)
        {
            return picked.Error;
        }

        return picked.Value is { } chosen
            ? await AutoHandover(ctx, card, (at.Row, chosen.Plan, place.Value, chosen.Message), (noteId, at.Failed), cancellationToken).ConfigureAwait(false)
            : await WriteNote(ctx, (card.Card.Id, noteId, at.KeyLaunch.Value, NoneReadyText(ctx, at.Row, at.Failed)), cancellationToken).ConfigureAwait(false);
    }

    private static string NoneReadyText(CardSwitchAuto ctx, LaunchRow row, LaunchRow? failed) => failed is not null
        ? $"{CardAgents.Name(failed.Target.Value)} could not start: {CleanReason(failed.Message, failed.Code ?? "start failed")}. No other agent is ready to take over."
        : $"{CardAgents.Name(row.Target.Value)} hit its usage limit{ResetClause(ctx.Readiness.UsedUpUntil(row.Target.Value))}, and no other agent is ready to take over.";

    private async ValueTask<Result<(CardSwitchPlan Plan, NewCardWake Message)?>> PickNext(
        BoardCardDetail card, LaunchRow current, LaunchId keyLaunch, HashSet<string> tried, CancellationToken cancellationToken)
    {
        foreach (var agent in _order)
        {
            if (tried.Contains(agent))
            {
                continue;
            }

            var message = AutoMessage(card.Card.Id, keyLaunch, agent);
            var plan = await first.Plan(card, message, current, cancellationToken).ConfigureAwait(false);
            if (plan.IsSuccess)
            {
                return (plan.Value, message);
            }

            if (!IsAgentUnready(plan.Error))
            {
                return plan.Error;
            }
        }

        return Results.Success<(CardSwitchPlan, NewCardWake)?>(value: null);
    }

    private static bool IsAgentUnready(Error error) =>
        string.Equals(error.Code, SindriErrors.WakeAgentUnavailable.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.WakeOutOfUsage.Code, StringComparison.Ordinal)
        || string.Equals(error.Code, SindriErrors.LaunchBudgetReached.Code, StringComparison.Ordinal);

    // why: an automatic switch never blocks on a background command, records what ended, and keeps going once the old agent is stopped
    private async ValueTask<Result<Unit>> AutoHandover(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Old, CardSwitchPlan Plan, LaunchTakeover Place, NewCardWake Message) at, (string NoteId, LaunchRow? Failed) why, CancellationToken cancellationToken)
    {
        var bg = BackgroundOf(ctx, at.Old);
        if (at.Old.Live && (await stop.End(card.Card.Id, at.Old, cancellationToken).ConfigureAwait(false)).IsError)
        {
            return Unit.Value;
        }

        var notes = await handoff.Of(card, at.Place, CancellationToken.None).ConfigureAwait(false);
        var told = await first.Switch(card, at.Message, at.Plan with { Handoff = notes }, ctx.Scrubber.Scrub, CancellationToken.None).ConfigureAwait(false);
        if (told.IsError)
        {
            return told.Error;
        }

        var nextLaunch = told.Value.Launch ?? at.Plan.First.Launch.Value;
        var aimed = await Reaim(ctx, card.Card.Id, why.Failed?.Id ?? at.Old.Id, nextLaunch).ConfigureAwait(false);
        if (aimed.IsError)
        {
            return aimed.Error;
        }

        var text = HandoverNote(at.Old, at.Plan.Agent, why.Failed, bg);
        var written = await WriteNote(ctx, (card.Card.Id, why.NoteId, nextLaunch, text), CancellationToken.None).ConfigureAwait(false);
        await seat.Shown(CancellationToken.None).ConfigureAwait(false);
        return written;
    }

    private static (bool Ended, DateTimeOffset? Since) BackgroundOf(CardSwitchAuto ctx, LaunchRow old) =>
        old.Live && ctx.Files.BackgroundRunning(old.Id) ? (true, ctx.Files.BackgroundSince(old.Id)) : (false, null);

    private static async ValueTask<Result<Unit>> Reaim(CardSwitchAuto ctx, BoardCardId card, LaunchId from, string to)
    {
        var waiting = await WaitingFor(ctx, card, from, carries: null, CancellationToken.None).ConfigureAwait(false);
        return waiting.IsError ? waiting.Error : await AimWaiting(ctx, waiting.Value, to).ConfigureAwait(false);
    }

    private static string HandoverNote(LaunchRow old, string nextAgent, LaunchRow? failed, (bool Ended, DateTimeOffset? Since) bg)
    {
        var newName = CardAgents.Name(nextAgent);
        if (failed is not null)
        {
            return $"{CardAgents.Name(failed.Target.Value)} could not start: {CleanReason(failed.Message, failed.Code ?? "start failed")}. {newName} takes over.";
        }

        var oldName = CardAgents.Name(old.Target.Value);
        return $"{newName} takes over from {oldName} because {oldName} hit its usage limit.{BackgroundClause(bg.Ended, bg.Since)}";
    }

    private static NewCardWake AutoMessage(BoardCardId card, LaunchId from, string agent) =>
        new(card, DeterministicId($"card-limit-switch:{from.Value}:{agent}"), Hash(string.Empty), string.Empty, "workflow") { Actor = AutoActor, Agent = agent };

    private static string LimitNoteId(LaunchId launch) => DeterministicId($"card-limit:{launch.Value}");

    private static string ResetClause(DateTimeOffset? resets) =>
        resets is { } at ? string.Create(CultureInfo.InvariantCulture, $" (resets {at.UtcDateTime:yyyy-MM-dd HH:mm} UTC)") : string.Empty;

    private static string BackgroundClause(bool ended, DateTimeOffset? since) => !ended ? string.Empty
        : since is { } at ? string.Create(CultureInfo.InvariantCulture, $" A background command running since {at.UtcDateTime:yyyy-MM-dd HH:mm} UTC was ended.")
        : " A running background command was ended.";
}
