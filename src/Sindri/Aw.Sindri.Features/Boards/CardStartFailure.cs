using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Why the card's last start or resume failed, on a seat where nothing runs and a wake still works. It has a field of its own: an app that knows only
/// 'refusal' would take the button away. It comes from the launch's row, so it outlives a restart and goes with the next start that works.
/// </summary>
internal static partial class CardStartFailure
{
    private const int ReasonMax = 200;

    private static readonly TimeSpan _atOnce = TimeSpan.FromSeconds(10);

    // the causes that only the launch's own message can name: what happened, and what to repair before another press
    private static readonly Dictionary<string, (string What, string First)> _withReason = new(StringComparer.Ordinal)
    {
        [SindriErrors.LaunchNoViewer.Code] = ("There is no terminal window to open the agent in", "Run Sindri where it can open one"),
        [SindriErrors.LaunchFormUnsupported.Code] = ("The agent can't run with the chosen model or permissions", "Choose another model or agent"),
        [SindriErrors.LaunchSandboxUnavailable.Code] = ("The sandbox isn't available on this computer", "Run sindri doctor and repair what it says"),
        [SindriErrors.LaunchUnconfinable.Code] = ("The agent can't be kept inside its permissions", "Choose another model or agent"),
        [SindriErrors.LaunchSelfCheckFailed.Code] = ("The sandbox's self-check failed", "Repair what it names (sindri doctor lists it)"),
        [SindriErrors.LaunchLoginUnavailable.Code] = ("The agent's sign-in for this work isn't ready", "Sign it in with sindri sandbox login"),
        [SindriErrors.LaunchGitHubTokenFailed.Code] = ("Sindri couldn't make a GitHub token for the agent", "Check the GitHub connection"),
        [SindriErrors.LaunchPrePushForeign.Code] = ("Sindri couldn't write its pre-push guard", "Check the repository's hooks folder"),
        [SindriErrors.LaunchT3Unavailable.Code] = ("T3 Code can't be reached", "Start T3 Code"),
        [SindriErrors.LaunchT3NoProject.Code] = ("The repository isn't a T3 Code project", "Add it in T3 Code"),
        [SindriErrors.LaunchT3NoProvider.Code] = ("T3 Code can't run that agent", "Name another agent"),
    };

    /// <summary><paramref name="seat"/>, with the reason where the launch of the card that was asked for last failed.</summary>
    internal static async ValueTask<Result<CardAgentSeat>> Tell(IViewReader views, ITextScrubber scrubber, BoardCardDetail card, CardAgentSeat seat, CancellationToken cancellationToken)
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

        // why: a workflow step's launch is not the card's start: it only clears an older reason
        return last is not null && string.IsNullOrEmpty(last.Step.Run) && Why(last, scrubber) is { } why ? seat with { LastFailure = Told(why, seat) with { Session = CardSessionLinks.RefOf(last.Id) }, Waiting = Columns(seat.Waiting) } : seat;
    }

    // why: a column does not ask again after a failed start, so its waiting line says how to send it
    private static IReadOnlyList<CardWaitingMessage> Columns(IReadOnlyList<CardWaitingMessage> waiting) =>
        [.. waiting.Select(static w => string.Equals(w.Source, CardColumnLines.Source, StringComparison.Ordinal) ? w with { Note = "The column does not try again by itself. Move the card out of the column and back." } : w)];

    // why: 'First' is what to do before a press helps: null when pressing again is enough, a whole sentence when it ends with a full stop
    private static (string Code, string What, string? First)? Why(LaunchRow launch, ITextScrubber scrubber)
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
        var reason = Reason(launch.Message, scrubber);
        var (what, first) = code switch
        {
            _ when Is(code, SindriErrors.LaunchTimedOut) => Slow(launch.Message ?? string.Empty, code, reason),
            _ when Is(code, SindriErrors.LaunchAgentMissing) => (Named("The agent's program was not found", reason.Length > 0 ? reason : Program(launch.Target)), "Install it"),
            _ when Is(code, SindriErrors.LaunchRepoMissing) => ("The agent's checkout could not be made.", "Check the repository on this computer"),
            _ when Is(code, SindriErrors.LaunchViewerFailed) => ("The agent's terminal window didn't open.", null),
            _ when Is(code, SindriErrors.LauncherInvalid) => ("Sindri's launcher.json isn't valid.", "Correct the file"),
            _ when Is(code, SindriErrors.LaunchInterrupted) => ("Sindri stopped while the agent was starting.", null),
            _ when Is(code, SindriErrors.LaunchInProgress) => ("Another start was still under way.", null),
            _ when Is(code, SindriErrors.LaunchBudgetReached) => ("The agent's budget for today is used up.", "Start it tomorrow, or raise the budget."),   // why: a press before that is refused again
            _ when Is(code, SindriErrors.LaunchSessionWait) => (Named("The agent has to wait", reason), "Wait for memory or for the other agent to end."),
            _ when _withReason.TryGetValue(code, out var known) => (Named(known.What, reason), known.First),
            _ => Unlisted(code, reason),
        };
        return (code, what, first);
    }

    // the name a person installs, where the launch recorded nothing
    private static string Program(AgentId target) => target.Value switch
    {
        "claude-code" => "claude",
        "cursor" => "cursor-agent",
        "antigravity" => "agy",
        _ => target.Value,
    };

    private static (string What, string? First) Unlisted(string code, string reason) =>
        (Named($"The agent didn't start ({code})", reason), reason.Length == 0 ? null : "Repair that");

    private static string Named(string what, string reason) => reason.Length == 0 ? $"{what}." : $"{what}: {reason}.";

    // the launch's own words on one line, without what the redaction hides or an environment's values
    private static string Reason(string? message, ITextScrubber scrubber)
    {
        // why: the message's own "(... fix: ...)" tail names commands, and the card already says what to do
        var line = FixTail.Replace((message ?? string.Empty).Split('\n', 2)[0].Trim(), string.Empty);
        var safe = Assignment.Replace(scrubber.Scrub(line), "${name}=...").TrimEnd('.', ' ');
        return safe.Length <= ReasonMax ? safe : safe[..(char.IsHighSurrogate(safe[ReasonMax - 1]) ? ReasonMax - 1 : ReasonMax)] + "...";
    }

    [GeneratedRegex(@"\b(?<name>[A-Z][A-Z0-9_]{2,})=(?:""[^""]*""|'[^']*'|\S+)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Assignment { get; }

    [GeneratedRegex(@"\s*\((?:[^()]|\([^()]*\))*\bfix:(?:[^()]|\([^()]*\))*\)[. ]*$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FixTail { get; }

    // one code, several causes: the launch's message tells them apart
    private static (string What, string? First) Slow(string message, string code, string reason)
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

        return Has(message, "within") ? ("The agent didn't start in time.", null) : Unlisted(code, reason);
    }

    private static CardSeatRefusal Told((string Code, string What, string? First) why, CardAgentSeat seat)
    {
        var press = seat.Resumable && string.Equals(seat.State, "ended", StringComparison.Ordinal) ? "Resume" : "Start";
        var fix = why.First switch
        {
            null => $"Press {press} to try again.",
            { } whole when whole.EndsWith('.') => whole,
            _ => $"{why.First}, then press {press}.",
        };
        return new CardSeatRefusal(why.Code, why.What, seat.Waiting is { Count: > 0 } ? "Your message is kept. " + fix : fix);
    }

    private static bool Is(string? code, ErrorDefinition error) => string.Equals(code, error.Code, StringComparison.Ordinal);

    private static bool Has(string message, string part) => message.Contains(part, StringComparison.Ordinal);
}
