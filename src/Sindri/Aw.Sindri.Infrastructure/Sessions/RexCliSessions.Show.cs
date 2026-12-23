using System.Text.Json;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Puts a session in front of the owner (issue 5769). A Rex app window that already has the session attached is reused; else the app opens a new window and shows it there.
/// A Rex that is not running is opened first. Every failure says what Rex answered, and a timeout is never read as a setting.
/// </summary>
internal sealed partial class RexCliSessions
{
    private const int RexMessageLimit = 200;
    private const string RemoteControlFix = "turn on Remote Control in Rex: Settings > General > Client Info";
    private static readonly TimeSpan _appStartPoll = TimeSpan.FromMilliseconds(250);

    // One press's whole wait, for the server and for the app's window together. The app gives up on the request at 120 s.
    private static readonly TimeSpan _startLimit = TimeSpan.FromSeconds(15);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // The CLI can print its version offline. Listing sessions requires a server and also supplies the tmux lookup.
    private string? ListSessions(RexBinary rex, long pressed, CancellationToken cancellationToken)
    {
        var sessions = _cli.Call(rex, RexArgv.ListSessions(), standardInput: null, cancellationToken);
        if (sessions is null && RaiseApp(cancellationToken))
        {
            _ = Within(pressed, left => (sessions = _cli.Call(rex, RexArgv.ListSessions(), standardInput: null, cancellationToken, left)) is not null, cancellationToken);
        }

        return sessions;
    }

    private TimeSpan Left(long pressed) => _startLimit - _clock.GetElapsedTime(pressed);

    // Asks until done or until the press is 15 s old. Each question gets only the time that is left.
    private bool Within(long pressed, Func<TimeSpan, bool> done, CancellationToken cancellationToken)
    {
        while (Left(pressed) > _appStartPoll)
        {
            Pause(_appStartPoll, cancellationToken);
            // why: a pause can run long, and no question may get a limit of zero or less.
            if (cancellationToken.IsCancellationRequested || Left(pressed) <= TimeSpan.Zero)
            {
                return false;
            }

            if (done(Left(pressed)))
            {
                return true;
            }
        }

        return false;
    }

    private void Pause(TimeSpan time, CancellationToken cancellationToken)
    {
        if (pause is not null)
        {
            pause(time);
        }
        else
        {
            _ = cancellationToken.WaitHandle.WaitOne(time);
        }
    }

    private Result<Unit> Show(RexBinary rex, string session, string? window, long pressed, CancellationToken cancellationToken)
    {
        var client = FindAppClient(rex, RexArgv.ListSessionClients(session), cancellationToken);
        if (client is null)
        {
            if ((client = AwaitAppClient(rex, pressed, cancellationToken)) is null)
            {
                return Unavailable("the session is in Rex, but no Rex window is connected to show it", "open Rex and press Open in Rex again");
            }

            // why: never repeated; after a timeout the window may still open.
            var opened = _cli.Run(rex, RexArgv.NewWindow(client), standardInput: null, cancellationToken);
            if (opened is not { Outcome: ToolOutcome.Exited, ExitCode: 0 })
            {
                return NotShown(opened);
            }
        }

        var selected = _cli.Run(rex, RexArgv.SelectSession(client, session, window), standardInput: null, cancellationToken);
        _ = RaiseApp(cancellationToken);
        return selected is { Outcome: ToolOutcome.Exited, ExitCode: 0 } ? Unit.Value : NotShown(selected);
    }

    // The kind of failure is read from all of Rex's answer; only one cut and redacted line of it is shown.
    private static Error NotShown(ToolRun run)
    {
        const string lead = "the session is in Rex, but";
        if (run.Outcome == ToolOutcome.TimedOut || Says(run, "code=timeout"))
        {
            return Unavailable($"{lead} Rex did not answer in time and may still show it", "look at Rex before you press again");
        }

        if (Says(run, "code=not_supported"))
        {
            return Unavailable($"{lead} this Rex app does not offer that action", "update Rex");
        }

        if (Says(run, "code=not_found") || Says(run, "code=client_unavailable"))
        {
            return Unavailable($"{lead} the Rex app was busy or had just disconnected", "press Open in Rex again");
        }

        var said = RexSaid(run.Error);
        return Unavailable(
            said.Length == 0 ? $"{lead} Rex did not show it" : $"{lead} Rex answered: {said}",
            Says(run, "remote control") ? RemoteControlFix : "look at Rex, then press Open in Rex again");
    }

    private static bool Says(ToolRun run, string what) => run.Error.Contains(what, StringComparison.OrdinalIgnoreCase);

    // Rex's own first line: redacted, without control characters and cut to a length a card can hold.
    private static string RexSaid(string error)
    {
        var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        var clean = new string([.. Redactor.Default.Scrub(line).Text.Where(static c => !char.IsControl(c))]);
        return clean.Length <= RexMessageLimit ? clean : clean[..RexMessageLimit];
    }

    // A closed Rex.app is opened and given a few seconds to connect.
    private string? AwaitAppClient(RexBinary rex, long pressed, CancellationToken cancellationToken)
    {
        var client = FindAppClient(rex, RexArgv.ListClients(), cancellationToken);
        if (client is null && RaiseApp(cancellationToken))
        {
            _ = Within(pressed, left => (client = FindAppClient(rex, RexArgv.ListClients(), cancellationToken, left)) is not null, cancellationToken);
        }

        return client;
    }

    // False when this box has no way to open the app.
    private bool RaiseApp(CancellationToken cancellationToken)
    {
        if (activateApp is not null)
        {
            activateApp();
            return true;
        }

        if (systemFolders is null && OperatingSystem.IsMacOS() && File.Exists("/usr/bin/open"))
        {
            _ = runner.Run("/usr/bin/open", ["-a", "Rex"], TimeSpan.FromSeconds(3), options: null, cancellationToken);
            return true;
        }

        return false;
    }

    private string? FindAppClient(RexBinary rex, string[] list, CancellationToken cancellationToken, TimeSpan? atMost = null)
    {
        if (_cli.Call(rex, list, standardInput: null, cancellationToken, atMost) is not { } json)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryArray(doc.RootElement, "clients", out var clients))
            {
                return null;
            }

            foreach (var item in clients.EnumerateArray())
            {
                // why: a dropped app stays listed as `lost` for up to a minute.
                if (string.Equals(Str(item, "connection_state"), "connected", StringComparison.Ordinal)
                    && item.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object
                    && string.Equals(Str(info, "kind"), "app", StringComparison.Ordinal)
                    && ValidId(Str(item, "client_id")) is { } cid)
                {
                    return cid;
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex client ls output
        }

        return null;
    }
}
