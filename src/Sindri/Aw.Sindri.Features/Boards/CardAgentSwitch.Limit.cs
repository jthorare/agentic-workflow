using System.Globalization;
using Aw.Kernel;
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
            if (!await IsLimited(ctx, row, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var one = await LimitOne(ctx, row, cancellationToken).ConfigureAwait(false);
            outcome = outcome.IsError ? outcome : one;
        }

        return outcome;
    }

    private static async ValueTask<bool> IsLimited(CardSwitchAuto ctx, LaunchRow row, CancellationToken cancellationToken)
    {
        if (!row.Live)
        {
            return row.Ended is { Reason: SessionEndReason.Limit, Kind: null };
        }

        if (ctx.Files.TakenOver(row.Id))
        {
            return false;
        }

        if (ctx.Files.TurnLimitAt(row.Id) is not null || CodexLimited(ctx, row))
        {
            return true;
        }

        return await ProxyLimited(ctx, row, cancellationToken).ConfigureAwait(false);
    }

    private static bool CodexLimited(CardSwitchAuto ctx, LaunchRow row) =>
        ctx.Codex is not null && string.Equals(row.Target.Value, "codex", StringComparison.Ordinal)
        && FolderOf(ctx, row) is { } folder && ctx.Codex.Stopped(folder, row.OutcomeAt ?? row.RequestedAt);

    private static string? FolderOf(CardSwitchAuto ctx, LaunchRow row) =>
        row.Folder ?? ctx.Files.SessionNote(row.Id)?.Worktree;

    private static async ValueTask<bool> ProxyLimited(CardSwitchAuto ctx, LaunchRow row, CancellationToken cancellationToken) =>
        ctx.Terminal is not null && !ctx.Files.ToolRunning(row.Id)
        && (ctx.Files.TurnFailedAt(row.Id) is not null || string.Equals(row.Target.Value, CardAgents.Claude, StringComparison.Ordinal))
        && LaunchLimitText.IsProxyLimit(await ctx.Terminal.Tail(row.Id, cancellationToken).ConfigureAwait(false));

    private async ValueTask<Result<Unit>> LimitOne(CardSwitchAuto ctx, LaunchRow row, CancellationToken cancellationToken)
    {
        var read = await ReadRequest(ctx, row.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card: { } card } request)
        {
            return read.IsError ? read.Error : Unit.Value;
        }

        var noteId = LimitNoteId(row.Id);
        var noted = await AlreadyNoted(ctx, card, noteId, cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value)
        {
            return noted.IsError ? noted.Error : Unit.Value;
        }

        return await UnderLock(ctx, card, detail => LimitLocked(ctx, detail, (row, request), noteId, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> LimitLocked(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Row, ItemOpenRequested Request) at, string noteId, CancellationToken cancellationToken)
    {
        var noted = await AlreadyNoted(ctx, card.Card.Id, noteId, cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value)
        {
            return noted.IsError ? noted.Error : Unit.Value;
        }

        var idle = await IdleForCard(ctx, card, at.Row, cancellationToken).ConfigureAwait(false);
        if (idle.IsError || !idle.Value)
        {
            return idle.IsError ? idle.Error : Unit.Value;
        }

        var setting = await SwitchSetting(ctx, cancellationToken).ConfigureAwait(false);
        if (setting.IsError || !setting.Value)
        {
            return setting.IsError ? setting.Error : await LimitOff(ctx, card.Card.Id, at.Row, noteId, cancellationToken).ConfigureAwait(false);
        }

        return await AutoSwitch(ctx, card, at, noteId, cancellationToken).ConfigureAwait(false);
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
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Row, ItemOpenRequested Request) at, string noteId, CancellationToken cancellationToken)
    {
        var place = await takeovers.Of(at.Row.Id, card.Card.Id, at.Row.Item, cancellationToken).ConfigureAwait(false);
        if (place.IsError)
        {
            var text = $"{CardAgents.Name(at.Row.Target.Value)} hit its usage limit, and no other agent could take over: {CleanReason(place.Error.Message, place.Error.Code)}.";
            return await WriteNote(ctx, (card.Card.Id, noteId, at.Row.Id.Value, text), cancellationToken).ConfigureAwait(false);
        }

        var tried = await TriedChain(ctx, card.Card.Id, at.Row, at.Request, cancellationToken).ConfigureAwait(false);
        var picked = tried.IsError ? tried.Error : await PickNext(card, at.Row, tried.Value, cancellationToken).ConfigureAwait(false);
        if (picked.IsError)
        {
            return picked.Error;
        }

        if (picked.Value is not { } chosen)
        {
            var name = CardAgents.Name(at.Row.Target.Value);
            var text = $"{name} hit its usage limit{ResetClause(ctx.Readiness.UsedUpUntil(at.Row.Target.Value))}, and no other agent is ready to take over.";
            return await WriteNote(ctx, (card.Card.Id, noteId, at.Row.Id.Value, text), cancellationToken).ConfigureAwait(false);
        }

        return await AutoHandover(ctx, card, (at.Row, chosen.Plan, place.Value, chosen.Message), noteId, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Result<HashSet<string>>> TriedChain(
        CardSwitchAuto ctx, BoardCardId card, LaunchRow current, ItemOpenRequested request, CancellationToken cancellationToken)
    {
        var tried = new HashSet<string>(StringComparer.Ordinal) { current.Target.Value };
        var cur = request;
        for (var hop = 0; hop < MaxChainHops; hop++)
        {
            var step = await PreviousInChain(ctx, card, cur, cancellationToken).ConfigureAwait(false);
            if (step.IsError || step.Value.Previous is not { } prev)
            {
                return step.IsError ? step.Error : tried;
            }

            if (step.Value.Limited)
            {
                _ = tried.Add(prev.Target.Value);
            }

            cur = prev;
        }

        return tried;
    }

    private static async ValueTask<Result<(ItemOpenRequested? Previous, bool Limited)>> PreviousInChain(
        CardSwitchAuto ctx, BoardCardId card, ItemOpenRequested cur, CancellationToken cancellationToken)
    {
        if (cur.Resumes is { } resumed)
        {
            var prev = await ReadRequest(ctx, resumed, cancellationToken).ConfigureAwait(false);
            return prev.IsError ? prev.Error : (prev.Value, false);
        }

        if (cur.TakesOverFrom is not { } from)
        {
            return (null, false);
        }

        var limited = await AlreadyNoted(ctx, card, LimitNoteId(from), cancellationToken).ConfigureAwait(false);
        if (limited.IsError || !limited.Value)
        {
            return limited.IsError ? limited.Error : (null, false);
        }

        var prevReq = await ReadRequest(ctx, from, cancellationToken).ConfigureAwait(false);
        return prevReq.IsError ? prevReq.Error : (prevReq.Value, true);
    }

    private async ValueTask<Result<(CardSwitchPlan Plan, NewCardWake Message)?>> PickNext(
        BoardCardDetail card, LaunchRow current, HashSet<string> tried, CancellationToken cancellationToken)
    {
        foreach (var agent in _order)
        {
            if (tried.Contains(agent))
            {
                continue;
            }

            var message = AutoMessage(card.Card.Id, current.Id, agent);
            var plan = await first.Plan(card, message, current, cancellationToken).ConfigureAwait(false);
            if (plan.IsSuccess)
            {
                return (plan.Value, message);
            }
        }

        return Results.Success<(CardSwitchPlan, NewCardWake)?>(value: null);
    }

    // why: an automatic switch never blocks on a background command, records what ended, and keeps going once the old agent is stopped
    private async ValueTask<Result<Unit>> AutoHandover(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Old, CardSwitchPlan Plan, LaunchTakeover Place, NewCardWake Message) at, string noteId, CancellationToken cancellationToken)
    {
        var bgRunning = at.Old.Live && ctx.Files.BackgroundRunning(at.Old.Id);
        var bgSince = bgRunning ? ctx.Files.BackgroundSince(at.Old.Id) : null;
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
        var waiting = await WaitingFor(ctx, card.Card.Id, at.Old.Id, carries: null, CancellationToken.None).ConfigureAwait(false);
        var aimed = waiting.IsError ? waiting.Error : await AimWaiting(ctx, waiting.Value, nextLaunch).ConfigureAwait(false);
        if (aimed.IsError)
        {
            return aimed.Error;
        }

        var oldName = CardAgents.Name(at.Old.Target.Value);
        var newName = CardAgents.Name(at.Plan.Agent);
        var text = $"{newName} takes over from {oldName} because {oldName} hit its usage limit.{BackgroundClause(bgRunning, bgSince)}";
        var written = await WriteNote(ctx, (card.Card.Id, noteId, nextLaunch, text), CancellationToken.None).ConfigureAwait(false);
        await seat.Shown(CancellationToken.None).ConfigureAwait(false);
        return written;
    }

    private static NewCardWake AutoMessage(BoardCardId card, LaunchId from, string agent) =>
        new(card, DeterministicId($"card-limit-switch:{from.Value}:{agent}"), Hash(string.Empty), string.Empty, "workflow")
        {
            Actor = AutoActor,
            Agent = agent,
        };

    private static string LimitNoteId(LaunchId launch) => DeterministicId($"card-limit:{launch.Value}");

    private static string ResetClause(DateTimeOffset? resets) =>
        resets is { } at ? string.Create(CultureInfo.InvariantCulture, $" (resets {at.UtcDateTime:yyyy-MM-dd HH:mm} UTC)") : string.Empty;

    private static string BackgroundClause(bool ended, DateTimeOffset? since) => !ended ? string.Empty
        : since is { } at ? string.Create(CultureInfo.InvariantCulture, $" A background command running since {at.UtcDateTime:yyyy-MM-dd HH:mm} UTC was ended.")
        : " A running background command was ended.";
}
