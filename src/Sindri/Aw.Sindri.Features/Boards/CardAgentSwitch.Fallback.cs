using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <content>Failed-switch fallback: when a switched-to agent fails to start, resumes the old conversation once and re-aims waiting messages (issue 5696).</content>
internal sealed partial class CardAgentSwitch
{
    private const string AutoActor = "service:sindri";

    private async ValueTask<Result<Unit>> FallbackPass(CardSwitchAuto ctx, CancellationToken cancellationToken)
    {
        var listed = await ctx.Views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var outcome = Results.Success(Unit.Value);
        foreach (var row in listed.Value.Where(static r => r is { State: LaunchState.Failed, Mode: LaunchMode.Open } && string.IsNullOrEmpty(r.Step.Run)))
        {
            var one = await FallbackOne(ctx, row, cancellationToken).ConfigureAwait(false);
            outcome = outcome.IsError ? outcome : one;
        }

        return outcome;
    }

    private async ValueTask<Result<Unit>> FallbackOne(CardSwitchAuto ctx, LaunchRow failed, CancellationToken cancellationToken)
    {
        var read = await ReadRequest(ctx, failed.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card: { } card, TakesOverFrom: { } from } request)
        {
            return read.IsError ? read.Error : Unit.Value;
        }

        var noteId = FallbackNoteId(failed.Id);
        var noted = await AlreadyNoted(ctx, card, noteId, cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value)
        {
            return noted.IsError ? noted.Error : Unit.Value;
        }

        return await UnderLock(ctx, card, detail => FallbackLocked(ctx, detail, (failed, request, from), noteId, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> FallbackLocked(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Failed, ItemOpenRequested Request, LaunchId From) at, string noteId, CancellationToken cancellationToken)
    {
        var noted = await AlreadyNoted(ctx, card.Card.Id, noteId, cancellationToken).ConfigureAwait(false);
        if (noted.IsError || noted.Value)
        {
            return noted.IsError ? noted.Error : Unit.Value;
        }

        var idle = await IdleForCard(ctx, card, at.Failed, cancellationToken).ConfigureAwait(false);
        if (idle.IsError || !idle.Value)
        {
            return idle.IsError ? idle.Error : Unit.Value;
        }

        var old = await ctx.Views.Get<LaunchRow>(ViewNames.Launches, at.From.Value, cancellationToken).ConfigureAwait(false);
        return old.IsError ? old.Error : await FallbackTo(ctx, card, (at.Failed, at.Request, old.Value), noteId, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> FallbackTo(
        CardSwitchAuto ctx, BoardCardDetail card, (LaunchRow Failed, ItemOpenRequested Request, LaunchRow? Old) at, string noteId, CancellationToken cancellationToken)
    {
        var failedName = CardAgents.Name(at.Failed.Target.Value);
        var reason = CleanReason(at.Failed.Message, at.Failed.Code ?? "start failed");
        if (at.Old is not { } previous)
        {
            return await WriteNote(ctx, (card.Card.Id, noteId, at.Failed.Id.Value, $"{failedName} could not start: {reason}. The earlier agent could not be found to resume."), cancellationToken).ConfigureAwait(false);
        }

        var resumed = await ResumeOld(ctx, card, previous, (at.Failed.Id, at.Request.Carries), cancellationToken).ConfigureAwait(false);
        var oldName = CardAgents.Name(previous.Target.Value);
        var text = resumed.IsSuccess
            ? $"{failedName} could not start: {reason}. {oldName} goes on."
            : $"{failedName} could not start: {reason}. {oldName} could not resume: {CleanReason(resumed.Error.Message, resumed.Error.Code)}.";
        var written = await WriteNote(ctx, (card.Card.Id, noteId, resumed.IsSuccess ? resumed.Value.Value : at.Failed.Id.Value, text), CancellationToken.None).ConfigureAwait(false);
        if (resumed.IsSuccess)
        {
            await seat.Shown(CancellationToken.None).ConfigureAwait(false);
        }

        return written;
    }

    // why: finishes the owner's own switch press, so Codex and Antigravity resume without hitting ComesBackUnasked
    private static async ValueTask<Result<LaunchId>> ResumeOld(
        CardSwitchAuto ctx, BoardCardDetail card, LaunchRow previous, (LaunchId Failed, IReadOnlyList<string>? Carries) from, CancellationToken cancellationToken)
    {
        if (previous.ResumableId is null)
        {
            return SindriErrors.LaunchNoSession.With("its conversation id was not recorded");
        }

        var next = await ctx.Resume.Next(previous, cancellationToken).ConfigureAwait(false);
        if (next.IsError)
        {
            return next.Error;
        }

        var waiting = await WaitingFor(ctx, card.Card.Id, from.Failed, from.Carries, cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        if (!next.Value.Asked)
        {
            var hasText = waiting.Value.Any(static w => w.Payload.Length > 0);
            var started = await ctx.Resume.Start(card.Card.Id, previous, (next.Value.Launch, hasText, ForMessage: hasText), cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;
            }
        }

        var aimed = await AimWaiting(ctx, waiting.Value, next.Value.Launch.Value).ConfigureAwait(false);
        return aimed.IsError ? aimed.Error : next.Value.Launch;
    }

    private static async ValueTask<Result<IReadOnlyList<CardWake>>> WaitingFor(
        CardSwitchAuto ctx, BoardCardId card, LaunchId launch, IReadOnlyList<string>? carries, CancellationToken cancellationToken)
    {
        var open = await ctx.Wakes.Open(card, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        return Results.Success<IReadOnlyList<CardWake>>([
            .. open.Value.Where(w => w is { State: CardWakeState.Waiting, Failed: false }
                && (string.Equals(w.Launch, launch.Value, StringComparison.Ordinal) || carries?.Contains(w.Request, StringComparer.Ordinal) == true)),
        ]);
    }

    private static async ValueTask<Result<Unit>> AimWaiting(CardSwitchAuto ctx, IReadOnlyList<CardWake> waiting, string launch)
    {
        foreach (var wake in waiting)
        {
            if (string.Equals(wake.Launch, launch, StringComparison.Ordinal))
            {
                continue;
            }

            var aimed = await ctx.Wakes.Aim(wake.Request, launch, CancellationToken.None).ConfigureAwait(false);
            if (aimed.IsError)
            {
                return aimed.Error;
            }
        }

        return Unit.Value;
    }

    private static async ValueTask<Result<bool>> IdleForCard(CardSwitchAuto ctx, BoardCardDetail card, LaunchRow anchor, CancellationToken cancellationToken)
    {
        var runs = await CardRunIndex.Fresh(ctx.Views, cancellationToken).ConfigureAwait(false);
        var owned = runs.IsError ? runs.Error : await ctx.Own.Of(card, cancellationToken).ConfigureAwait(false);
        var listed = owned.IsError ? owned.Error : await ctx.Views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        if (runs.Value.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return false;
        }

        return !HasOtherLaunch(ctx, card, anchor, owned.Value, listed.Value);
    }

    private static bool HasOtherLaunch(
        CardSwitchAuto ctx, BoardCardDetail card, LaunchRow anchor, IReadOnlyList<(LaunchId Launch, LaunchRow? Row)> owned, IReadOnlyList<LaunchRow> launches) =>
        owned.Any(o => o.Launch != anchor.Id && (o.Row is null || o.Row.Live || LaunchRules.InFlight(o.Row, ctx.Proof.Now) || o.Row.Sequence > anchor.Sequence))
        || CardSessionLinks.Follow(launches, CardSessionLinks.Of(card)).Any(l => l.Live && l.Id != anchor.Id);

    private static async ValueTask<Result<ItemOpenRequested?>> ReadRequest(CardSwitchAuto ctx, LaunchId launch, CancellationToken cancellationToken)
    {
        var entry = await ctx.Ledger.ByKey(CardFirstLook.Key(launch), cancellationToken).ConfigureAwait(false);
        if (entry.IsError || entry.Value is null)
        {
            return entry.IsError ? entry.Error : Results.Success<ItemOpenRequested?>(value: null);
        }

        var payload = ctx.Events.Payload<ItemOpenRequested>(entry.Value);
        return payload.IsError ? Results.Success<ItemOpenRequested?>(value: null) : Results.Success<ItemOpenRequested?>(payload.Value);
    }

    private static async ValueTask<Result<Unit>> UnderLock(
        CardSwitchAuto ctx, BoardCardId card, Func<BoardCardDetail, ValueTask<Result<Unit>>> act, CancellationToken cancellationToken)
    {
        var ran = await ctx.Gate.Automated(card, async (_, ct) =>
        {
            var read = await ctx.Cards.Get(card, ct).ConfigureAwait(false);
            return read.IsError || read.Value is not { Card: { HandsOff: false, Archived: false } } detail
                ? (read.IsError ? read.Error : Results.Success(Unit.Value))
                : await act(detail).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
        return ran.IsError && string.Equals(ran.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal) ? Unit.Value : ran;
    }

    private static async ValueTask<Result<bool>> AlreadyNoted(CardSwitchAuto ctx, BoardCardId card, string noteId, CancellationToken cancellationToken)
    {
        var existing = await ctx.Ledger.ByKey($"board.card.replied:{card.Value}:{noteId}", cancellationToken).ConfigureAwait(false);
        return existing.IsError ? existing.Error : existing.Value is not null;
    }

    private static ValueTask<Result<Unit>> WriteNote(
        CardSwitchAuto ctx, (BoardCardId Card, string Id, string Launch, string Text) note, CancellationToken cancellationToken) =>
        ctx.History.Record(new CardWake(note.Card, note.Id, Hash(note.Text), note.Text, CardWakeState.Delivered) { Actor = AutoActor, Launch = note.Launch }, cancellationToken);

    private static string FallbackNoteId(LaunchId failed) => DeterministicId($"card-switch-fallback:{failed.Value}");

    private static string DeterministicId(string key) => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16)).ToString("D");

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string CleanReason(string? message, string fallback)
    {
        var line = (message ?? string.Empty).Split('\n', 2)[0].Trim().TrimEnd('.');
        return line.Length == 0 ? fallback : line;
    }
}
