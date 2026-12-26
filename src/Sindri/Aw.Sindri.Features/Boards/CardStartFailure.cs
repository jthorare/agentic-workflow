using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Why the card's last start or resume failed, on a seat where nothing runs and a wake still works. It has a field of its own: an app that knows only
/// 'refusal' would take the button away. It comes from the launch's row, so it outlives a restart and goes with the next start that works.
/// </summary>
internal static class CardStartFailure
{
    private static readonly TimeSpan _atOnce = TimeSpan.FromSeconds(10);

    /// <summary><paramref name="seat"/>, with the reason where the launch of the card that was asked for last failed.</summary>
    internal static async ValueTask<Result<CardAgentSeat>> Tell(IViewReader views, BoardCardDetail card, CardAgentSeat seat, CancellationToken cancellationToken)
    {
        if (seat is not { Route: "wake", State: "none" or "ended", Refusal: null })
        {
            return seat;
        }

        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        // the sessions the card links, and the steps of the card's runs: a workflow's launch has no link
        var ofRuns = runs.Value.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        var last = CardSessionLinks.Follow(listed.Value, CardSessionLinks.Of(card))
            .Concat(listed.Value.Where(l => l.Step.Run is { } run && ofRuns.Contains(run)))
            .Where(static l => l.Mode != LaunchMode.Attach)
            .OrderByDescending(static l => l.RequestedAt).ThenByDescending(static l => l.Sequence)
            .FirstOrDefault();

        return last is not null && Why(last) is { } why ? seat with { LastFailure = Told(why, seat) } : seat;
    }

    // why: the row's own message names commands, limits and paths; the card says what happened in plain words. 'First' is what to do before a press helps
    private static (string Code, string What, string? First)? Why(LaunchRow launch)
    {
        // why: a person who quits the agent leaves it with 0
        if (launch is { State: LaunchState.Started, OutcomeAt: { } began, Ended: { Reason: SessionEndReason.Exit, ExitCode: not (null or 0) } end } && end.At - began <= _atOnce)
        {
            return (SindriErrors.LaunchInterrupted.Code, "The agent ended at once.", "Check that the agent runs in a terminal");
        }

        // why: a conversation that can't go on is no failed start; the seat says that the conversation is lost
        if (launch.State != LaunchState.Failed || Is(launch.Code, SindriErrors.LaunchNoSession))
        {
            return null;
        }

        var code = launch.Code ?? SindriErrors.LaunchTimedOut.Code;
        var (what, first) = code switch
        {
            _ when Is(code, SindriErrors.LaunchTimedOut) => Slow(launch.Message ?? string.Empty, code),
            _ when Is(code, SindriErrors.LaunchAgentMissing) => ("The agent's program was not found.", "Install it"),
            _ when Is(code, SindriErrors.LaunchRepoMissing) => ("The agent's checkout could not be made.", "Check the repository on this computer"),
            _ when Is(code, SindriErrors.LaunchViewerFailed) => ("The agent's terminal window didn't open.", null),
            _ when Is(code, SindriErrors.LauncherInvalid) => ("Sindri's launcher.json isn't valid.", "Correct the file"),
            _ when Is(code, SindriErrors.LaunchInterrupted) => ("Sindri stopped while the agent was starting.", null),
            _ when Is(code, SindriErrors.LaunchBudgetReached) => ("The agent's budget for today is used up.", string.Empty),
            _ => ($"The agent didn't start ({code}).", null),
        };
        return (code, what, first);
    }

    // one code, several causes: the launch's message tells them apart
    private static (string What, string? First) Slow(string message, string code)
    {
        if (Has(message, "tmux is not installed") || Has(message, "tmux not-installed"))
        {
            return ("tmux is not installed, or did not run.", "Install tmux");
        }

        if (Has(message, "tmux too-old"))
        {
            return ("tmux is too old. Sindri needs tmux 3.2 or newer.", "Update tmux");
        }

        if (Has(message, "tmux did not start the session within"))
        {
            return ("tmux did not answer in time.", null);
        }

        if (Has(message, "tmux could not start the session"))
        {
            return ("tmux could not start the session.", null);
        }

        return Has(message, "within") ? ("The agent didn't start in time.", null) : ($"The agent didn't start ({code}).", null);
    }

    private static CardSeatRefusal Told((string Code, string What, string? First) why, CardAgentSeat seat)
    {
        var press = seat.Resumable && string.Equals(seat.State, "ended", StringComparison.Ordinal) ? "Resume" : "Start";
        var fix = why.First switch
        {
            null => $"Press {press} to try again.",
            "" => "Start it tomorrow, or raise the budget.",   // why: a press before that is refused again
            _ => $"{why.First}, then press {press}.",
        };
        return new CardSeatRefusal(why.Code, why.What, seat.Waiting is { Count: > 0 } ? "Your message is kept. " + fix : fix);
    }

    private static bool Is(string? code, ErrorDefinition error) => string.Equals(code, error.Code, StringComparison.Ordinal);

    private static bool Has(string message, string part) => message.Contains(part, StringComparison.Ordinal);
}
