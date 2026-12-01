using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;

namespace Aw.Sindri.Features.SnoozeHomeRow;

/// <summary>
/// Snooze on a Home row (home spec §5.3, §10): the owner names the version it read, a different current version is SND-HOME-003 and nothing is written.
/// The time is a preset or typed text, read by <see cref="HomeSnoozeWhen"/> in the owner's zone (SND-HOME-007 unreadable, SND-HOME-008 past or over 365 days).
/// It appends 'home.row.snoozed' at version + 1. A session is refused (SND-AUTH-002). The answer is the row as the view will hold it once the projector folds the event.
/// </summary>
/// <param name="view">The Home view.</param>
/// <param name="writer">Appends the event under the held lease.</param>
/// <param name="callers">The caller.</param>
/// <param name="clock">The clock.</param>
internal sealed class SnoozeHomeRowService(IHomeViewReader view, HomeOwnerWriter writer, ICallerContextAccessor callers, TimeProvider clock) : IService<SnoozeHomeRowRequest, SnoozeHomeRowResponse>
{
    public async ValueTask<Result<SnoozeHomeRowResponse>> Handle(SnoozeHomeRowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.Class is not (CallerClass.Human or CallerClass.Service))
        {
            return SindriErrors.AuthRefused.With("Snooze on Home is the owner's to do; a session can't (fix: ask the owner)");
        }

        if (request.Version < 1)
        {
            return SindriErrors.HomeVersionMissing.With("name the row version you read (fix: --version N, or read the row first)");
        }

        if (string.IsNullOrWhiteSpace(request.Until) == string.IsNullOrWhiteSpace(request.Preset))
        {
            return SindriErrors.InvalidInput.With("name exactly one of until (a typed time) and preset (later-today, tomorrow, monday, next-week)");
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

        var until = string.IsNullOrWhiteSpace(request.Preset) ? HomeSnoozeWhen.Parse(request.Until!, clock) : HomeSnoozeWhen.Preset(request.Preset, clock);
        if (until.IsError)
        {
            return until.Error;
        }

        var next = row.Version + 1;
        var payload = new HomeRowSnoozed(row.Id, next, until.Value, request.UnlessReplied);
        var written = await writer.Append(EventTypes.HomeRowSnoozed, payload, Key(row, next), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new SnoozeHomeRowResponse(row with { Version = next, State = HomeState.Snoozed, SnoozeUntil = until.Value });
    }

    // the catalog's key shape: 'home.row.snoozed:<rowId>:v<version>'
    private static string Key(HomeRow row, long version) => string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowSnoozed}:{row.Id.Value}:v{version}");
}
