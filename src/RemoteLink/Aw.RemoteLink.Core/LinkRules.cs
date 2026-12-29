using System.Globalization;
using System.Text;

namespace Aw.RemoteLink.Core;

/// <summary>The link's pure decisions: waits, which failures try again, and how text from a remote machine becomes safe to show.</summary>
public static class LinkRules
{
    /// <summary>How often a connected link is probed.</summary>
    public static readonly TimeSpan ProbeEvery = TimeSpan.FromSeconds(15);

    /// <summary>How long the old link has to answer after a return or a changed network before a new tunnel is dialled beside it.</summary>
    public static readonly TimeSpan ReturnPatience = TimeSpan.FromSeconds(1.5);

    /// <summary>The dials of a lost or raced link begin at least this far apart, so however often returns and network changes come there are at most 30 a minute.</summary>
    public static readonly TimeSpan DialGap = TimeSpan.FromSeconds(2);

    /// <summary>How long a new forward has to answer.</summary>
    public static readonly TimeSpan ReadyWithin = TimeSpan.FromSeconds(20);

    /// <summary>The cap of one command on the computer.</summary>
    public static readonly TimeSpan CommandWithin = TimeSpan.FromSeconds(30);

    /// <summary>How long a started Sindri has to show up as running.</summary>
    public static readonly TimeSpan StartWithin = TimeSpan.FromSeconds(30);

    /// <summary>The wait between two polls of the forward's first answer.</summary>
    public static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(250);

    /// <summary>The wait between two status reads while a started Sindri comes up.</summary>
    public static readonly TimeSpan StartPollEvery = TimeSpan.FromSeconds(1);

    /// <summary>The wait before the next try at a Sindri whose remote port is still opening.</summary>
    public static readonly TimeSpan StartingRetry = TimeSpan.FromSeconds(10);

    /// <summary>Failed probes in a row that make a connected link a dropped one (a phone that slept keeps a dead session for a while).</summary>
    public const int ProbeFailures = 2;

    /// <summary>How many reconnect tries a lost link makes by default before it ends as <see cref="LinkFailure.ConnectionLost"/>: the backoff reaches 15 s on the fifth.</summary>
    public const int ReconnectTries = 20;

    /// <summary>How many reconnect tries a Sindri that isn't running gets before the link ends as <see cref="LinkFailure.SindriNotRunning"/>: 30 seconds of waiting.</summary>
    public const int RestartTries = 5;

    /// <summary>The cleaned text is cut to this many characters.</summary>
    public const int CleanLimit = 300;

    /// <summary>The code Sindri gives a remote port that is closed only because it is still opening.</summary>
    internal const string PortOpeningCode = "SND-REMOTE-024";

    private const int NotFoundExit = 127;

    /// <summary>The wait before a reconnect try: 1, 2, 4, 8, then 15 seconds.</summary>
    /// <param name="attempt">The try, from 1.</param>
    /// <returns>The wait.</returns>
    public static TimeSpan Backoff(int attempt) => TimeSpan.FromSeconds(attempt switch
    {
        <= 1 => 1,
        2 => 2,
        3 => 4,
        4 => 8,
        _ => 15,
    });

    /// <summary>
    /// The wait before a try of a link with <see cref="LinkEnvironment.KeepTrying"/>: 1, 2, 4, 8, 16, then 30 seconds. The link shortens each by up to a
    /// fifth at random, so that phones and terminals that lost the same computer don't come back in the same second.
    /// </summary>
    /// <param name="attempt">The try, from 1.</param>
    /// <returns>The longest wait.</returns>
    public static TimeSpan KeptPause(int attempt) => TimeSpan.FromSeconds(attempt switch
    {
        <= 4 => Backoff(attempt).TotalSeconds,
        5 => 16,
        _ => 30,
    });

    /// <summary>
    /// Whether a reconnect tries again by itself after this failure. Anything a person must fix ends the reconnect. A Sindri that isn't running gets the first
    /// <see cref="RestartTries"/> tries: 'sindri restart' and an update take it away for a moment. So does a refused forward: on a server that allows only Sindri's
    /// port, a port where nothing listens yet can look the same.
    /// </summary>
    /// <param name="failure">What went wrong.</param>
    /// <param name="attempt">The try that failed, from 1.</param>
    /// <returns>True to wait and try again.</returns>
    public static bool Retries(LinkFailure failure, int attempt) =>
        failure is LinkFailure.Unreachable or LinkFailure.ConnectionRefused or LinkFailure.Other or LinkFailure.SindriDataUnreadable or LinkFailure.SindriStarting or LinkFailure.PortClosed || (failure is LinkFailure.SindriNotRunning or LinkFailure.ForwardingRefused && attempt < RestartTries);

    /// <summary>
    /// Makes text from a remote machine safe to show: drops every control character (C0 and C1, so no terminal escape survives), turns each run
    /// of whitespace into one space, and cuts to 300 characters with an ellipsis.
    /// </summary>
    /// <param name="text">What the remote machine or the library wrote.</param>
    /// <returns>The clean text.</returns>
    public static string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var clean = new StringBuilder(Math.Min(text.Length, CleanLimit + 1));
        var gap = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                gap = clean.Length > 0;
            }
            else if (!char.IsControl(c))
            {
                _ = gap ? clean.Append(' ').Append(c) : clean.Append(c);
                gap = false;
            }
        }

        return clean.Length > CleanLimit ? clean.ToString(0, CleanLimit).TrimEnd() + "…" : clean.ToString();
    }

    /// <summary>
    /// Says why a command's answer couldn't be read. What the computer wrote on standard output is never shown or stored (a pair answer holds the code):
    /// only the last line of standard error, cleaned. Three cases are told apart: a Sindri answered in a shape this build can't read, a Sindri said an
    /// 'SND-' line, or the login shell couldn't run the command at all.
    /// </summary>
    /// <param name="verb">The command's name for the message, such as 'remote status'.</param>
    /// <param name="run">What the command did.</param>
    /// <returns>One clean line.</returns>
    public static string Unreadable(string verb, SshRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var exit = run.ExitCode.ToString(CultureInfo.InvariantCulture);
        var said = LastLine(run.Stderr);
        if (run.Stdout.Split('\n').Any(static l => l.TrimStart().StartsWith('{')))
        {
            return Clean($"'sindri {verb} --json' answered in a shape this app can't read (exit {exit}, stderr: {said}). Update Sindri on the computer or this app.");
        }

        return run.Stderr.Contains("SND-", StringComparison.Ordinal)
            ? Clean($"'sindri {verb} --json' said: {said} (exit {exit})")
            : Clean($"the login shell on the computer couldn't run 'sindri {verb} --json': exit {exit}, {said}. It needs sh, bash or zsh as login shell.");
    }

    /// <summary>Whether a command ended because the computer has no 'sindri' command.</summary>
    /// <param name="run">What the command did.</param>
    /// <returns>True when the exit code is 127.</returns>
    public static bool NoSindri(SshRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.ExitCode == NotFoundExit;
    }

    /// <summary>The last non-empty line of a text, cleaned, or a fixed phrase for no text.</summary>
    /// <param name="text">What a command wrote.</param>
    /// <returns>The line.</returns>
    public static string LastLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "nothing on stderr" : Clean(lines[^1]);
    }
}
