using System.Globalization;
using System.Security.Cryptography;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>The widgets: what they show, what a silent notification does, and where their buttons lead. Call it on the UI thread.</summary>
internal sealed partial class PhoneIntentHost
{
    private PendingNavigation? _door;

    /// <summary>Gets what keeps the widgets current, or null where there are none.</summary>
    internal WidgetSnapshotBuilder? Widgets { get; }

    /// <summary>A button of a widget opened the app. Its computer and door are checked here; the lock and the deadline are checked again before a page shows.</summary>
    /// <param name="utf8Json">What the button left in the shared App Group.</param>
    /// <returns>Ends when the way is kept, or when the computers were read again.</returns>
    internal async Task OpenDoor(ReadOnlyMemory<byte> utf8Json)
    {
        if (WidgetDoor.Decode(utf8Json.Span) is not { IsSuccess: true, Value: var door } || !door.IsOpen(Ports.Clock.GetUtcNow()))
        {
            return;
        }

        if (string.Equals(door.Door, WidgetDoor.Refresh, StringComparison.Ordinal))
        {
            _ = await (Widgets?.Refresh(only: null, CancellationToken.None) ?? Task.FromResult(result: false)).ConfigureAwait(true);
            return;
        }

        // "All computers" has no page of its own: the one used last opens.
        var last = _runner.ResolveComputer(computerIdOrName: null);
        var computer = string.Equals(door.ComputerId, WidgetSnapshot.AllComputersId, StringComparison.Ordinal) && last.IsSuccess
            ? last.Value.Saved.Computer.Id.Value
            : door.ComputerId;
        if (PendingNavigation.Parse(computer, door.Door, door.ExpiresAt, door.Nonce) is not { } target)
        {
            return;
        }

        if (_phone is { } phone)
        {
            await phone.Navigate(target).ConfigureAwait(true);
        }
        else
        {
            _door = target;
        }
    }

    /// <summary>A silent notification came. A locked phone can't read its key, so nothing is tried then.</summary>
    /// <param name="unlocked">Whether iOS lets the app read its keys now.</param>
    /// <param name="open">The install id of the computer that sent it.</param>
    /// <param name="computerOf">Finds the saved computer of an install. It reads the keychain.</param>
    /// <returns>What iOS is told.</returns>
    internal async Task<WidgetPushResult> Pushed(bool unlocked, string? open, Func<InstallId, Task<ComputerId?>> computerOf)
    {
        if (!unlocked || Widgets is null || InstallId.Create(open) is not { IsSuccess: true } install ||
            await computerOf(install.Value).ConfigureAwait(true) is not { } computer)
        {
            return WidgetPushResult.NoData;
        }

        return await Widgets.Refresh(computer, CancellationToken.None).ConfigureAwait(true) ? WidgetPushResult.NewData : WidgetPushResult.Failed;
    }

    /// <summary>The app left the screen: the widgets show what the person did in it.</summary>
    /// <returns>Ends when the computer answered, or didn't in time.</returns>
    internal Task RefreshAfterLeaving() => _phone?.Session.Current is { } computer && Widgets is { } widgets
        ? widgets.Refresh(computer.Id, CancellationToken.None)
        : Task.CompletedTask;

    private void OpenKeptDoor(PhoneViewModel phone)
    {
        if (_door is { } target)
        {
            _door = null;
            new PhoneCommand(() => phone.Navigate(target)).Execute(parameter: null);
        }
    }

    private async Task<WidgetRead> ReadForWidgets(ComputerId computer, CancellationToken cancellationToken)
    {
        try
        {
            var read = await _runner.ExecuteAsync("RefreshWidgets", computer.Value, isIdempotentRead: true, ReadLists, cancellationToken).ConfigureAwait(false);
            return read.Match(
                static lists => lists,
                static error => new WidgetRead(string.Equals(error.Code, PhoneIntentErrors.AuthRequired.Code, StringComparison.Ordinal)
                    ? WidgetReadState.AccessEnded : WidgetReadState.Offline));
        }
        catch (CryptographicException)
        {
            return new WidgetRead(WidgetReadState.NotAsked);   // the phone was locked in between
        }
    }

    // Without what waits on the owner a widget has nothing true to say, so only that read decides whether the computer answered.
    private static async Task<Result<WidgetRead>> ReadLists(IntentRunContext run, CancellationToken cancellationToken)
    {
        var waits = run.Api.NeedsYou(run.Address, cancellationToken);
        var reviews = run.Api.Reviews(run.Address, cancellationToken);
        var boards = run.Api.ListBoards(run.Address, cancellationToken);
        await Task.WhenAll(waits, reviews, boards).ConfigureAwait(false);
        var inbox = await waits.ConfigureAwait(false);
        if (inbox.IsError)
        {
            return inbox.Error;
        }

        var rows = inbox.Value.Rows;
        return new WidgetRead(
            WidgetReadState.Answered,
            new WidgetSection(rows.Count, [.. rows.Take(WidgetSnapshot.MaxItemsPerSection)
                .Select(static r => new WidgetItemSummary(r.Id, r.Title, r.Repo, r.Urgency, r.HighRisk != false))]),
            (await reviews.ConfigureAwait(false)).Match<WidgetSection?>(Waiting, static _ => null),
            (await boards.ConfigureAwait(false)).Match<WidgetSection?>(
                static list => new WidgetSection(list.Boards?.Count ?? 0, [.. (list.Boards ?? []).Take(WidgetSnapshot.MaxItemsPerSection)
                    .Select(static b => new WidgetItemSummary(b.Id, b.Name, b.Repo))]),
                static _ => null));
    }

    private static WidgetSection Waiting(ReviewList list)
    {
        var rows = IntentSpokenFormatter.WaitingRows(list);
        return new WidgetSection(rows.Count, [.. rows.Take(WidgetSnapshot.MaxItemsPerSection)
            .Select(static r => new WidgetItemSummary($"{r.Repo}#{r.Number.ToString(CultureInfo.InvariantCulture)}", r.Title, r.Repo))]);
    }
}
