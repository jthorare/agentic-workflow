using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The tmux <see cref="ISessionHost"/> (API P10a, unit U5): sessions on the Sindri-owned server ('tmux -L sindri-launch'), named
/// 'snd-&lt;launchId&gt;'. Every call is one bounded tmux process with TMUX removed from its environment, so a Sindri that was
/// itself started from a tmux pane never reaches that pane's server. The session's environment and argv go in through a
/// 0600 launch script in a 0700 per-launch directory that the script deletes as its first step, so the tmux command stays
/// short (tmux caps one command near 16 KB); the server's global environment is never written ('set-environment -g' is
/// never run), so one launch's secret can't leak into the next.
/// </summary>
internal sealed partial class TmuxSessionHost(TmuxHostOptions options, TimeProvider? clock = null, ISessionProcesses? processes = null, Action<string>? warn = null) : ISessionHost, ISessionPanes
{
    private readonly ISessionProcesses _processes = processes ?? new OsSessionProcesses();
    private static readonly TimeSpan _callBudget = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _versionBudget = TimeSpan.FromSeconds(15);   // a start waits on 'tmux -V': a slow answer must not read as "not installed"
    private static readonly (int Major, int Minor) _minimum = (3, 2);

    /// <inheritdoc/>
    public HostKind Kind => HostKind.Tmux;

    /// <inheritdoc/>
    public async ValueTask<Result<HostRef>> Start(HostSession session, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Argv.Count == 0)
        {
            return KernelErrors.Invalid.With("A session needs a command to run");
        }

        if (session.Env.Keys.FirstOrDefault(key => !ShellName.IsMatch(key)) is { } badName)
        {
            return KernelErrors.Invalid.With($"A session environment name is not a shell name: {badName}");
        }

        var name = new HostRef(HostKind.Tmux, session.Name);
        using var limit = new CancellationTokenSource(timeout, clock ?? TimeProvider.System);   // one deadline over the whole start: the version check and new-session share it
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            return await HostProblem(deadline.Token).ConfigureAwait(false) is { } problem
                ? problem
                : await Launch(session, name, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _ = await Stop(name, CancellationToken.None).ConfigureAwait(false);   // overran: the session must not appear later
            return SindriErrors.LaunchTimedOut.With($"tmux did not start the session within {timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s");
        }
        catch (OperationCanceledException)
        {
            _ = await Stop(name, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Win32Exception)
        {
            return SindriErrors.LaunchTimedOut.With(TmuxProblem.Of(TmuxProblem.NotInstalled, OperatingSystem.IsMacOS()).Text);
        }
    }

    private async ValueTask<Result<HostRef>> Launch(HostSession session, HostRef name, CancellationToken deadline)
    {
        var launchDir = TmuxLaunchScript.Write(options.TmuxTmpDir ?? Path.GetTempPath(), session);
        var started = false;
        TmuxRun created;
        try
        {
            created = await Run(Create(session, TmuxLaunchScript.PathOf(launchDir)), deadline, scrub: session.CleanEnvironment).ConfigureAwait(false);
            started = created.ExitCode == 0;
        }
        finally
        {
            if (!started)
            {
                TmuxLaunchScript.DeleteQuietly(launchDir);   // the script holds the session's env: it never stays on disk after a failed start
            }
        }

        if (started)
        {
            await ShowStatusLine(session, name, deadline).ConfigureAwait(false);
            return name;
        }

        return created.Error.Contains("duplicate session", StringComparison.Ordinal)
            ? KernelErrors.Conflict.With($"A session named {session.Name} already exists")
            : SindriErrors.LaunchTimedOut.With($"tmux could not start the session: {Short(created.Error)}");
    }

    /// <inheritdoc/>
    public async ValueTask<bool> Exists(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            return (await Run(["has-session", "-t", Target(host)], cancellationToken, _callBudget).ConfigureAwait(false)).ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<int> AttachedClients(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var listed = await Run(["list-clients", "-t", Target(host), "-F", "#{client_pid}"], cancellationToken, _callBudget).ConfigureAwait(false);
            return listed.ExitCode == 0 ? listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Count(static row => !(int.TryParse(row, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && OwnTmuxClients.Has(pid))) : 0;
        }
        catch (Win32Exception)
        {
            return 0;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return 0;
        }
    }

    /// <summary>Types <paramref name="text"/> and Enter into the session's pane (the idle sweep's one re-prompt).</summary>
    /// <param name="host">The session.</param>
    /// <param name="text">One line, typed literally.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="idle">Whether the agent's turn is known to be over; without it no Escape is pressed.</param>
    /// <returns>True when tmux took both keys; false when the session is gone, its prompt took no text or tmux could not be asked.</returns>
    internal async ValueTask<bool> SendLine(HostRef host, string text, CancellationToken cancellationToken, Func<bool>? idle = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        using var keyboard = await Keyboard(host, cancellationToken).ConfigureAwait(false);
        var (sent, _) = await TypeThenEnter(text, Prompt(host, _always, idle ?? _notKnown, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (sent == CardReplySend.Unknown)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return sent == CardReplySend.Sent;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> AttachArgv(HostRef host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return [options.Executable, "-L", options.Socket, "attach", "-t", Target(host)];
    }

    /// <inheritdoc/>
    public async ValueTask<HostFacts> Probe(CancellationToken cancellationToken)
    {
        try
        {
            var banner = await Exec(["-V"], socket: false, _versionBudget, cancellationToken).ConfigureAwait(false);
            var match = VersionPattern.Match(banner.Output);
            if (banner.ExitCode != 0 || !match.Success)
            {
                return banner.ExitCode == 0 && banner.Output.Contains("tmux", StringComparison.Ordinal)
                    ? new HostFacts(HostKind.Tmux, Present: true, banner.Output.Replace("tmux", "", StringComparison.Ordinal).Trim(), Problem: null)   // a development build ('master')
                    : new HostFacts(HostKind.Tmux, Present: false, Version: null, TmuxProblem.Broken);
            }

            var (major, minor) = (int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups["minor"].Value, CultureInfo.InvariantCulture));
            var version = string.Create(CultureInfo.InvariantCulture, $"{major}.{minor}");
            return (major, minor).CompareTo(_minimum) >= 0
                ? new HostFacts(HostKind.Tmux, Present: true, version, Problem: null)
                : new HostFacts(HostKind.Tmux, Present: false, version, TmuxProblem.TooOld);
        }
        catch (Win32Exception)
        {
            return new HostFacts(HostKind.Tmux, Present: false, Version: null, TmuxProblem.NotInstalled);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new HostFacts(HostKind.Tmux, Present: false, Version: null, TmuxProblem.NoAnswer);
        }
    }

    private async ValueTask<Error?> HostProblem(CancellationToken cancellationToken)
    {
        var facts = await Probe(cancellationToken).ConfigureAwait(false);
        return facts.Present
            ? null
            : SindriErrors.LaunchTimedOut.With(TmuxProblem.Of(facts.Problem, OperatingSystem.IsMacOS()).Text);
    }

    [GeneratedRegex(@"(?<major>\d+)\.(?<minor>\d+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionPattern { get; }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ShellName { get; }

    /// <summary>All of a session's pane, history and screen, wrapped lines joined; null when there is no such session.</summary>
    /// <remarks>
    /// The caller scrubs and then cuts. A read that starts inside a wrapped line would keep a token's tail without the prefix the redactor knows it by. So the whole
    /// history is read, and the first line is dropped wherever it can lack its start: under a history (tmux trims a full one by rows), with no history kept, and on
    /// the alternate screen, which keeps none of its own and is therefore read alone.
    /// </remarks>
    internal async Task<string?> Capture(string session, CancellationToken cancellationToken)
    {
        // the plain name: '=name' is no pane target; a launch's name is never the start of another's. One tmux call, so nothing scrolls between the two.
        var shown = await Run(["display-message", "-p", "-t", session, "#{alternate_on} #{history_size} #{history_limit}", ";", "capture-pane", "-p", "-J", "-S", "-", "-t", session],
            cancellationToken, _callBudget).ConfigureAwait(false);
        if (shown.ExitCode != 0 || shown.Output.Split('\n', 2) is not [var facts, var text] || facts.Trim().Split(' ') is not [var alternate, var history, var limit])
        {
            return null;
        }

        if (string.Equals(alternate, "1", StringComparison.Ordinal))
        {
            var screen = await Run(["capture-pane", "-p", "-J", "-t", session], cancellationToken, _callBudget).ConfigureAwait(false);
            return screen.ExitCode == 0 ? WithoutFirstLine(screen.Output) : null;
        }

        var whole = string.Equals(history, "0", StringComparison.Ordinal) && !string.Equals(limit, "0", StringComparison.Ordinal);
        return whole ? text : WithoutFirstLine(text);
    }

    // trailing blank rows are already trimmed, so a lone first line has no newline behind it
    private static string WithoutFirstLine(string text) => text.IndexOf('\n', StringComparison.Ordinal) is var end and >= 0 ? text[(end + 1)..] : string.Empty;

    private static string Target(HostRef host) => "=" + host.Name;   // '=' : this exact name, never a prefix

    private static string Short(string text) => text.Trim() is { Length: > 200 } t ? t[..200] : text.Trim();

    // why: remain-on-exit goes in the same tmux call, after ';', so the server sets it before it reaps the child: an agent that dies at once keeps its pane and its error text (#3466).
    // The plain name, not '=name': a window option takes a window target, and '=name' is not one (tmux 3.4: "no such window").
    private static List<string> Create(HostSession session, string script) =>
        ["new-session", "-d", "-s", session.Name, .. session.Size is { } size ? (string[])["-x", Text(size.Cols), "-y", Text(size.Rows)] : [], "-c", session.WorkDir, "sh", script,
            .. session.RemainOnExit ? (string[])[";", "set-option", "-t", session.Name, "remain-on-exit", "on"] : [],
            .. session.StartMark is { } mark ? (string[])[";", "set-option", "-t", session.Name, StartMarkOption, mark] : []];

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private Task<TmuxRun> Run(IReadOnlyList<string> args, CancellationToken cancellationToken, TimeSpan? budget = null, bool scrub = false) =>
        Exec(args, socket: true, budget, cancellationToken, scrub);


    private readonly record struct TmuxRun(int ExitCode, string Output, string Error);
}
