using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <content>A first start that ran out of time, so its message reached nobody.</content>
internal sealed partial class CardFirstLook
{
    /// <summary>
    /// The card's newest first start, when it held the message and ran out of time; null for any other newest start, and once <paramref name="most"/>
    /// starts with this message ran out of time.
    /// </summary>
    internal async ValueTask<Result<ItemOpenRequested?>> Late(CardWake wake, int most, CancellationToken cancellationToken)
    {
        ItemOpenRequested? newest = null;
        var late = 0;
        for (var attempt = 0; ; attempt++)
        {
            var asked = await ledger.ByKey(Key(Id(wake.Card, attempt)), cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value is null)
            {
                return Results.Success(late < most ? newest : null);
            }

            var ran = await RanOut(asked.Value, wake, cancellationToken).ConfigureAwait(false);
            if (ran.IsError)
            {
                return ran.Error;
            }

            newest = ran.Value;
            late += newest is null ? 0 : 1;
        }
    }

    // why: a switch that failed has a way back of its own (CardSwitchAuto)
    private async ValueTask<Result<ItemOpenRequested?>> RanOut(LedgerEvent asked, CardWake wake, CancellationToken cancellationToken)
    {
        var payload = events.Payload<ItemOpenRequested>(asked);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var request = payload.Value;
        if (request.TakesOverFrom is not null || request.Carries?.Contains(wake.Request, StringComparer.Ordinal) != true)
        {
            return Results.Success<ItemOpenRequested?>(value: null);
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, request.Launch.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : Results.Success(row.Value is { } launch && RanOut(launch) ? request : null);
    }

    // why: a tmux that is missing, too old or broken has the same code, and the next start would end the same way
    private static bool RanOut(LaunchRow launch) =>
        launch.State == LaunchState.Failed
        && (string.Equals(launch.Code, SindriErrors.LaunchInterrupted.Code, StringComparison.Ordinal)
            || string.Equals(launch.Code, SindriErrors.LaunchTimedOut.Code, StringComparison.Ordinal))
        && TmuxProblem.In(launch.Message ?? string.Empty, OperatingSystem.IsMacOS()) is null;
}
