using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;

namespace Aw.Sindri.Features.MarkHomeRowDone;

/// <summary>
/// Done and Undo on a Home row (home spec §5.4, §8): the owner names the version it read, a different current version is SND-HOME-003 and nothing is written.
/// Done appends 'home.row.done' at version + 1, with the PR head the owner saw on a PR row; Undo appends 'home.row.revived' while the Done is under 5 s old (SND-HOME-009 after).
/// A session is refused (SND-AUTH-002). The answer is the row as the view will hold it once the projector folds the event.
/// </summary>
/// <param name="view">The Home view.</param>
/// <param name="writer">Appends the event under the held lease.</param>
/// <param name="callers">The caller.</param>
/// <param name="clock">The clock.</param>
internal sealed class MarkHomeRowDoneService(IHomeViewReader view, HomeOwnerWriter writer, ICallerContextAccessor callers, TimeProvider clock) : IService<MarkHomeRowDoneRequest, MarkHomeRowDoneResponse>
{
    private static readonly TimeSpan _undoWindow = TimeSpan.FromSeconds(5);

    public async ValueTask<Result<MarkHomeRowDoneResponse>> Handle(MarkHomeRowDoneRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Refusal(request) is { } refused)
        {
            return refused;
        }

        var found = await view.Get(request.Id, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } row)
        {
            return SindriErrors.HomeNotFound.With($"No Home row {request.Id.Value}.");
        }

        if (row.Version != request.Version)
        {
            return SindriErrors.HomeVersionMismatch.With($"{row.Id.Value} is at version {row.Version.ToString(CultureInfo.InvariantCulture)}, not {request.Version.ToString(CultureInfo.InvariantCulture)} (fix: read the row again and retry)");
        }

        return request.Undo ? await Revive(row, cancellationToken).ConfigureAwait(false) : await Done(row, request.HeadSha, cancellationToken).ConfigureAwait(false);
    }

    // The checks made before the view is read: the caller, the version named and the PR head's shape.
    private Error? Refusal(MarkHomeRowDoneRequest request)
    {
        if (callers.Current?.Class is not (CallerClass.Human or CallerClass.Service))
        {
            return SindriErrors.AuthRefused.With("Done and Undo on Home are the owner's to do; a session can't (fix: ask the owner)");
        }

        if (request.Version < 1)
        {
            return SindriErrors.HomeVersionMissing.With("name the row version you read (fix: --version N, or read the row first)");
        }

        return request.HeadSha is { } sha && !(sha.Length is >= 7 and <= 64 && sha.All(char.IsAsciiHexDigit))
            ? SindriErrors.InvalidInput.With("headSha is a commit sha of 7 to 64 hex characters")
            : null;
    }

    // why: a row already done answers as it is, so a repeated Done (a second key press) writes nothing
    private async ValueTask<Result<MarkHomeRowDoneResponse>> Done(HomeRow row, string? headSha, CancellationToken cancellationToken)
    {
        if (row.State == HomeState.Done)
        {
            return new MarkHomeRowDoneResponse(row);
        }

        var now = clock.GetUtcNow();
        var next = row.Version + 1;
        var payload = new HomeRowDone(row.Id, next, now, HoldsPrHead(row.Kind) ? headSha : null);
        var written = await writer.Append(EventTypes.HomeRowDone, payload, Key(EventTypes.HomeRowDone, row, next), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new MarkHomeRowDoneResponse(row with { Version = next, State = HomeState.Done, DoneAt = now });
    }

    private async ValueTask<Result<MarkHomeRowDoneResponse>> Revive(HomeRow row, CancellationToken cancellationToken)
    {
        if (row.State != HomeState.Done || row.DoneAt is not { } doneAt)
        {
            return SindriErrors.HomeUndoExpired.With($"{row.Id.Value} isn't done, so there is nothing to undo");
        }

        if (clock.GetUtcNow() - doneAt > _undoWindow)
        {
            return SindriErrors.HomeUndoExpired.With($"{row.Id.Value} was marked done more than 5 seconds ago (fix: use Restore on the Done list)");
        }

        var next = row.Version + 1;
        var written = await writer.Append(EventTypes.HomeRowRevived, new HomeRowRevived(row.Id, next), Key(EventTypes.HomeRowRevived, row, next), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new MarkHomeRowDoneResponse(row with { Version = next, State = HomeState.Open, DoneAt = null });
    }

    private static bool HoldsPrHead(HomeKind kind) => kind is HomeKind.PrReadyMerge or HomeKind.ReviewRequested or HomeKind.ReviewNewCommits;

    // the catalog's key shape: 'home.row.done:<rowId>:v<version>'
    private static string Key(string type, HomeRow row, long version) => string.Create(CultureInfo.InvariantCulture, $"{type}:{row.Id.Value}:v{version}");
}
