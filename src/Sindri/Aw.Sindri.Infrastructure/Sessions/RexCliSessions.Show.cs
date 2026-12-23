using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Puts a session in front of the owner (issue 5769). A Rex app window that already has the session attached is reused; else the app opens a new window and shows it there.
/// A Rex that is not running is opened first. Every failure says what Rex answered, and a timeout is never read as a setting.
/// </summary>
internal sealed partial class RexCliSessions
{
    private const int AppStartAttempts = 20;
    private const int RexMessageLimit = 200;
    private const string RemoteControlFix = "turn on Remote Control in Rex: Settings > General > Client Info";
    private static readonly TimeSpan _appStartPoll = TimeSpan.FromMilliseconds(250);

    private bool ServerAnswers(RexBinary rex, CancellationToken cancellationToken)
    {
        if (_cli.Answers(rex, cancellationToken))
        {
            return true;
        }

        return RaiseApp(cancellationToken) && Within(() => _cli.Answers(rex, cancellationToken), cancellationToken);
    }

    private static bool Within(Func<bool> done, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < AppStartAttempts && !cancellationToken.WaitHandle.WaitOne(_appStartPoll); attempt++)
        {
            if (done())
            {
                return true;
            }
        }

        return false;
    }

    private Result<Unit> Show(RexBinary rex, string session, string? window, CancellationToken cancellationToken)
    {
        var client = FindAppClient(rex, RexArgv.ListSessionClients(session), cancellationToken);
        if (client is null)
        {
            if ((client = AwaitAppClient(rex, cancellationToken)) is null)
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

    private static Error NotShown(ToolRun run)
    {
        const string lead = "the session is in Rex, but";
        var said = RexSaid(run.Error);
        if (run.Outcome == ToolOutcome.TimedOut || said.Contains("code=timeout", StringComparison.Ordinal))
        {
            return Unavailable($"{lead} Rex did not answer in time and may still show it", "look at Rex before you press again");
        }

        if (said.Contains("code=not_supported", StringComparison.Ordinal))
        {
            return Unavailable($"{lead} this Rex app does not offer that action", "update Rex");
        }

        if (said.Contains("code=not_found", StringComparison.Ordinal) || said.Contains("code=client_unavailable", StringComparison.Ordinal))
        {
            return Unavailable($"{lead} the Rex app was busy or had just disconnected", "press Open in Rex again");
        }

        return Unavailable(said.Length == 0 ? $"{lead} Rex did not show it" : $"{lead} Rex answered: {said}", RemoteControlFix);
    }

    // Rex's own first line, without control characters and cut to a length a card can hold.
    private static string RexSaid(string error)
    {
        var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        var clean = new string([.. line.Where(static c => !char.IsControl(c))]);
        return clean.Length <= RexMessageLimit ? clean : clean[..RexMessageLimit];
    }

    // A closed Rex.app is opened and given a few seconds to connect.
    private string? AwaitAppClient(RexBinary rex, CancellationToken cancellationToken)
    {
        var client = FindAppClient(rex, RexArgv.ListClients(), cancellationToken);
        if (client is null && RaiseApp(cancellationToken))
        {
            _ = Within(() => (client = FindAppClient(rex, RexArgv.ListClients(), cancellationToken)) is not null, cancellationToken);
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

    private string? FindAppClient(RexBinary rex, string[] list, CancellationToken cancellationToken)
    {
        if (_cli.Call(rex, list, standardInput: null, cancellationToken) is not { } json)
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
