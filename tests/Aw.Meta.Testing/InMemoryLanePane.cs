using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory ILanePane: sessions are scripted per test and the wake lines are kept. A scripted screen is what the port gives: plain text, without a prompt Claude only suggests.</summary>
public sealed class InMemoryLanePane : ILanePane
{
    private readonly Dictionary<string, PaneState> _panes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _screens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _pids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _widths = new(StringComparer.Ordinal);
    private readonly List<(string Session, string Line)> _woken = [];

    /// <summary>Every (session, line) typed, in order.</summary>
    public IReadOnlyList<(string Session, string Line)> Woken => _woken;

    /// <summary>Makes <see cref="Capture"/> return this screen for the session; text typed and not yet submitted shows in the last prompt line, as in the real input box.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="screen">What the pane shows.</param>
    public void Show(string session, string screen) => _screens[session] = screen;

    /// <summary>When set, every wake fails with this message and types nothing.</summary>
    public string? WakeFailure { get; set; }

    /// <summary>Makes a session exist.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="command">The command running in its pane.</param>
    /// <param name="clients">How many clients are attached.</param>
    public void Put(string session, string command, int clients = 0) => _panes[session] = new PaneState(command, clients);

    /// <summary>How many Enter presses are swallowed (the text stays in the input box) before one submits.</summary>
    public int SwallowEnters { get; set; }

    /// <summary>How many leading characters the next typed text loses before it reaches the input box, as when a lane's prompt reads them as keys (#3443).</summary>
    public int EatNextTyped { get; set; }

    /// <summary>How many Escape presses were made.</summary>
    public int Escapes { get; private set; }

    private readonly Dictionary<string, string> _afterEscape = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Session, string Line), string> _afterSubmit = [];

    /// <summary>Makes the next Escape change what the session shows, as when it dismisses a menu.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="screen">What the pane shows after the Escape.</param>
    public void ShowAfterEscape(string session, string screen) => _afterEscape[session] = screen;

    private readonly Dictionary<string, Queue<string>> _afterBareEnter = new(StringComparer.Ordinal);

    /// <summary>Queues what the session shows after the next Enter pressed with nothing in the input box, as when Enter answers a confirm menu. Each Enter takes one queued screen.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="screen">What the pane shows after that Enter.</param>
    public void ShowAfterBareEnter(string session, string screen)
    {
        if (!_afterBareEnter.TryGetValue(session, out var queue))
        {
            _afterBareEnter[session] = queue = new Queue<string>();
        }

        queue.Enqueue(screen);
    }

    /// <summary>Makes a submitted line change what the session shows, as when Claude Code answers a slash command.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="line">The line that is submitted.</param>
    /// <param name="screen">What the pane shows once it is submitted.</param>
    public void ShowAfterSubmit(string session, string line, string screen) => _afterSubmit[(session, line)] = screen;

    /// <summary>Puts text in the session's input box that nobody submitted, as an earlier command leaves it; what is typed next goes after it.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="text">The text; each line is a row of the box.</param>
    public void Draft(string session, string text) => _pending[session] = text;

    private readonly Dictionary<string, string> _afterClear = new(StringComparer.Ordinal);

    /// <summary>Makes the next <see cref="ClearInput"/> change what the session shows, as when something is drawn over the input box.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="screen">What the pane shows after the clear.</param>
    public void ShowAfterClear(string session, string screen) => _afterClear[session] = screen;

    /// <summary>When set, <see cref="ClearInput"/> leaves the input box as it is, as when the agent ignores Ctrl+U.</summary>
    public bool IgnoreClear { get; set; }

    /// <summary>How many times the input box was cleared.</summary>
    public int Clears { get; private set; }

    /// <summary>The text typed into the session's input box and not yet submitted or cleared.</summary>
    /// <param name="session">The session name.</param>
    /// <returns>The text, empty when the box is empty.</returns>
    public string InputBox(string session) => _pending.GetValueOrDefault(session, string.Empty);

    /// <summary>How many Enter presses were made.</summary>
    public int Enters { get; private set; }

    /// <summary>Sets the pid of the process a session's pane started.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="pid">The pid.</param>
    public void SetPid(string session, int pid) => _pids[session] = pid;

    /// <summary>The width every pane has until <see cref="SetWidth"/> says otherwise.</summary>
    public const int DefaultWidth = 160;

    /// <summary>Sets a session's pane width in columns.</summary>
    /// <param name="session">The session name.</param>
    /// <param name="columns">The width.</param>
    public void SetWidth(string session, int columns) => _widths[session] = columns;

    /// <summary>Ends a session.</summary>
    /// <param name="session">The session name.</param>
    public void Remove(string session) => _ = _panes.Remove(session);

    /// <inheritdoc />
    public ValueTask<Result<PaneState?>> Probe(string session, CancellationToken cancellationToken) =>
        Done.Of(_panes.GetValueOrDefault(session));

    /// <inheritdoc />
    public ValueTask<Result<int?>> PanePid(string session, CancellationToken cancellationToken) =>
        Done.Of<int?>(_panes.ContainsKey(session) && _pids.TryGetValue(session, out var pid) ? pid : null);

    /// <inheritdoc />
    public ValueTask<Result<int?>> Width(string session, CancellationToken cancellationToken) =>
        Done.Of<int?>(_panes.ContainsKey(session) ? _widths.GetValueOrDefault(session, DefaultWidth) : null);

    /// <summary>The socket name <see cref="Socket"/> answers with.</summary>
    public string SocketName { get; set; } = "t1";

    /// <inheritdoc />
    public ValueTask<Result<string?>> Socket(CancellationToken cancellationToken) => Done.Of<string?>(SocketName);

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Type(string session, string text, CancellationToken cancellationToken)
    {
        if (WakeFailure is not null || !_panes.ContainsKey(session))
        {
            return Done.Failed<Unit>(MetaErrors.CommandFailed.With(WakeFailure ?? $"no such session: {session}"));
        }

        var eaten = Math.Min(EatNextTyped, text.Length);
        EatNextTyped = 0;
        _pending[session] = _pending.GetValueOrDefault(session, string.Empty) + text[eaten..];
        return Done.Unit();
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> PressEnter(string session, CancellationToken cancellationToken)
    {
        if (!_panes.ContainsKey(session))
        {
            return Done.Failed<Unit>(MetaErrors.CommandFailed.With($"no such session: {session}"));
        }

        Enters++;
        if (SwallowEnters > 0)
        {
            SwallowEnters--;
        }
        else if (_pending.Remove(session, out var text))
        {
            _woken.Add((session, text));
            if (_afterSubmit.TryGetValue((session, text), out var answered))
            {
                _screens[session] = answered;
            }
        }
        else if (_afterBareEnter.TryGetValue(session, out var queue) && queue.Count > 0)
        {
            _screens[session] = queue.Dequeue();
        }

        return Done.Unit();
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> PressEscape(string session, CancellationToken cancellationToken)
    {
        if (!_panes.ContainsKey(session))
        {
            return Done.Failed<Unit>(MetaErrors.CommandFailed.With($"no such session: {session}"));
        }

        Escapes++;
        if (_afterEscape.Remove(session, out var screen))
        {
            _screens[session] = screen;
        }

        return Done.Unit();
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> ClearInput(string session, CancellationToken cancellationToken)
    {
        if (!_panes.ContainsKey(session))
        {
            return Done.Failed<Unit>(MetaErrors.CommandFailed.With($"no such session: {session}"));
        }

        Clears++;
        if (!IgnoreClear)
        {
            ClearLastRow(session);
        }

        if (_afterClear.Remove(session, out var screen))
        {
            _screens[session] = screen;
        }

        return Done.Unit();
    }

    /// <summary>Runs after a pane was read, with its session name, as when the lane moves on right after the look.</summary>
    public Action<string>? AfterCapture { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<string>> Capture(string session, CancellationToken cancellationToken)
    {
        if (!_panes.ContainsKey(session))
        {
            return Done.Failed<string>(MetaErrors.CommandFailed.With($"no such session: {session}"));
        }

        var shown = _screens.TryGetValue(session, out var screen)
            ? WithTyped(screen, InputBox(session))
            : "some output\n" + new string('─', 20) + "\n" + Rows(InputBox(session)) + "\n" + new string('─', 20) + "\n";
        AfterCapture?.Invoke(session);
        return Done.Of(shown);
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Wake(string session, string line, CancellationToken cancellationToken)
    {
        if (WakeFailure is not null || !_panes.ContainsKey(session))
        {
            var reason = WakeFailure ?? $"no such session: {session}";
            return Done.Failed<Unit>(MetaErrors.CommandFailed.With(reason));
        }

        _woken.Add((session, line));
        return Done.Unit();
    }

    // One clear takes the row the cursor is on, the last one, and leaves the rows above it (#5410).
    private void ClearLastRow(string session)
    {
        var text = InputBox(session);
        var end = text.LastIndexOf('\n');
        if (end < 0)
        {
            _ = _pending.Remove(session);
        }
        else
        {
            _pending[session] = text[..end];
        }
    }

    // The box draws its first row after the mark and indents the others.
    private static string Rows(string typed) => "❯ " + typed.Replace("\n", "\n  ", StringComparison.Ordinal);

    private static string WithTyped(string screen, string typed)
    {
        if (typed.Length == 0)
        {
            return screen;
        }

        var lines = screen.Split('\n');
        var at = Array.FindLastIndex(lines, static l => l.StartsWith('❯'));
        if (at >= 0)
        {
            lines[at] = Rows(typed);
        }

        return string.Join('\n', lines);
    }
}
