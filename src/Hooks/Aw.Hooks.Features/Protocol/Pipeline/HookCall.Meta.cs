using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;
using static Aw.Hooks.Core.Model.HookEventKind;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string MetaBin => Env("AW_META_BIN", State + "/bin/aw-meta");
    private string LaneName => Env("AW_META_LANE");
    private string LaneFile => Env("AW_META_DIR", State + "/meta") + "/lane-sessions/" + LaneName;
    private string MetaLane => Field(Parse(Files.Read(Env("AW_META_CONFIG"))), "metaLane") is { Length: > 0 } lane ? lane : "meta";
    private bool InLane => LaneName.Length > 0 && Env("AW_META_TEAM").Length > 0;

    private Task<ProcessRunResult> MetaRun(string[] args, string? stdin = null)
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal) { ["AW_LOG_LEVEL"] = "none", ["AW_META_HOOK"] = Event };
        if (Env("AW_META_TEAM").Length == 0 && SocketTeam() is { Length: > 0 } team)
        {
            env["AW_META_TEAM"] = team;
        }

        return Run(MetaBin, args, stdin, 10000, env);
    }

    // The launcher names a team's tmux socket after the team. It counts only when that team exists on disk, as in scripts/meta-team-lib.sh.
    private string SocketTeam()
    {
        var socket = Env("TMUX").Split(',')[0];
        var name = socket[(socket.LastIndexOf('/') + 1)..];
        if (name == "default" || !Matches(name, @"^[a-z0-9][a-z0-9-]*\z"))
        {
            return "";
        }

        var root = State + "/meta";
        return Files.Exists(root + "/teams/" + name + "/team.json") || Field(Parse(Files.Read(root + "/team.json")), "team") == name ? name : "";
    }

    private bool _traceFailed;

    private void Trace(string action)
    {
        if (_traceFailed || !SafeId.TryFrom(LaneName, out _) || State.Length == 0)
        {
            return;
        }

        var path = LaneFile + ".hook";
        if (action == "not-own-agent" && Files.Stamp(path) > Files.Stamp(LaneFile))
        {
            return;
        }

        _traceFailed = action.EndsWith("-failed", StringComparison.Ordinal);
        _ = Files.Save(path, $"{Timestamp} {_name} {Event} {action}\n");
    }

    private bool CanReportLaunch() => State.Length > 0 || Env("AW_SINDRI_HOME").Length > 0;

    internal async Task<HookDecision> Report()
    {
        var launch = Env("AW_SINDRI_LAUNCH");
        if (!InLane && launch.Length == 0)
        {
            return Allow;
        }

        if (Sid.Length == 0)
        {
            return Fail(Field(Input, "session_id").Length == 0 ? "field-missing" : "id-invalid");
        }

        if (launch.Length > 0 && CanReportLaunch())
        {
            if (!SafeId.TryFrom(launch, out _))
            {
                return Fail("launch-id-invalid");
            }

            if (!Files.Save(Sindri + "/launches/" + launch + ".session-id", Sid + "\n"))
            {
                return Fail("write-failed");
            }
        }
        if (!InLane)
        {
            return Allow;
        }

        return await ReportLane().ConfigureAwait(false);
    }

    private async Task<HookDecision> ReportLane()
    {
        if (!SafeId.TryFrom(LaneName, out _))
        {
            return Fail("lane-name-invalid");
        }

        if (!Files.OwnAgent()) { Trace("not-own-agent"); return Allow; }
        if (Files.Read(LaneFile)?.TrimEnd() != Sid && !Files.Save(LaneFile, Sid + "\n"))
        {
            _ = Fail("write-failed");
        }

        Files.Remove(LaneFile + ".replied");
        Files.Remove(LaneFile + ".owed");
        Trace("ran");
        if (Files.Exists(Env("AW_META_CONFIG")) && MetaLane == LaneName && Files.Executable(MetaBin))
        {
            var result = await MetaRun(["role-set", "--session", Sid, "--name", Env("AW_META_TEAM") + "-" + LaneName]).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"role-set-exit-{result.ExitCode}"));
            }
        }
        return Allow;
    }

    internal async Task<HookDecision> Meta()
    {
        if (!Files.Executable(MetaBin))
        {
            return Allow;
        }

        if (_name == "meta-board-line")
        {
            if (!InLane)
            {
                return Allow;
            }

            var line = await MetaRun(["board-line"]).ConfigureAwait(false);
            return line.ExitCode == 0 ? Note(line.Stdout.TrimEnd()) : Fail(string.Create(CultureInfo.InvariantCulture, $"board-line-exit-{line.ExitCode}"));
        }
        if (_name == "meta-outbox")
        {
            var record = await MetaRun(["outbox-record"], _event.OriginalClaudePayload ?? _event.CanonicalJson).ConfigureAwait(false);
            if (record.ExitCode != 0)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"meta-exit-{record.ExitCode}"));
            }

            var warning = record.Stdout.Split('\n').FirstOrDefault(line => line.StartsWith("aw-meta: warning: ", StringComparison.Ordinal));
            return warning == null ? Allow : Note(warning);
        }
        return await MetaStop().ConfigureAwait(false);
    }

    private async Task<HookDecision> MetaStop()
    {
        // Only a validated id may become a filename. stop-check takes the original id as an argument.
        var session = Field(Input, "session_id");
        if (session.Length == 0 || _event.TranscriptPath is not { Length: > 0 } transcript)
        {
            return Fail("field-missing");
        }

        if (Sid.Length > 0)
        {
            await SyncProblems().ConfigureAwait(false);
        }

        string[] args = ["stop-check", "--session", session, "--transcript", transcript];
        var stop = await MetaRun(_event.StopHookActive ? [.. args, "--hook-active"] : args).ConfigureAwait(false);
        return StopResult(stop, "meta");
    }

    private HookDecision StopResult(ProcessRunResult result, string verb)
    {
        var output = (result.Stdout + result.Stderr).TrimEnd();
        return result.ExitCode switch
        {
            0 => Allow with { SystemMessage = output },
            1 => Block(output),
            _ => Fail(string.Create(CultureInfo.InvariantCulture, $"{verb}-exit-{result.ExitCode}") + MetaCode(output)),
        };
    }

    private static string MetaCode(string output) =>
        Matches(output, @"^AW-META-[0-9]{3}:") ? "-" + output[..11] : "";

    internal async Task<HookDecision> Lane()
    {
        if (!InLane || !SafeId.TryFrom(LaneName, out _))
        {
            return Allow;
        }

        if (!Files.Executable(MetaBin)) { Trace("aw-meta-missing"); return Allow; }
        if (!Files.OwnAgent()) { Trace("not-own-agent"); return Allow; }
        if (Files.Exists(Env("AW_META_CONFIG")) && MetaLane == LaneName)
        {
            return await TeamInbox().ConfigureAwait(false);
        }

        Trace("ran");
        if (_event.Event is Stop or AfterAgentResponse)
        {
            return await LaneStop().ConfigureAwait(false);
        }

        return await LaneInbox().ConfigureAwait(false);
    }

    private async Task<HookDecision> LaneInbox()
    {
        var inbox = await MetaRun(["lane-inbox"]).ConfigureAwait(false);
        if (inbox.ExitCode != 0) { Trace("lane-inbox-failed"); return Fail(string.Create(CultureInfo.InvariantCulture, $"lane-inbox-exit-{inbox.ExitCode}")); }
        if (inbox.Stdout.Length > 0)
        {
            Files.Remove(LaneFile + ".replied");
            Files.Remove(LaneFile + ".owed");
        }
        var board = await MetaRun(["board-line"]).ConfigureAwait(false);
        var text = (inbox.Stdout.TrimEnd() + "\n" + (board.ExitCode == 0 ? board.Stdout.TrimEnd() : "")).Trim();
        return _event.Event == UserPromptSubmit ? Text(text) : Note(text);
    }

    private async Task<HookDecision> TeamInbox()
    {
        Trace("meta-lane");
        if (_event.Event is not (UserPromptSubmit or SessionStart or PostToolUse))
        {
            return Allow;
        }

        var result = await MetaRun(["inbox", "--once"]).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"inbox-exit-{result.ExitCode}"));
        }

        var text = result.Stdout.TrimEnd();
        return _event.Event == UserPromptSubmit ? Text(text) : Note(text);
    }

    private async Task<HookDecision> LaneStop()
    {
        var message = _event.LastAssistantMessage ?? "";
        var marker = Regex.Matches(message, @"(?m)^[ \t>*#_`-]*REPLY TO META:(?:\*\*|__|`)?[ \t]*",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)).LastOrDefault();
        var reply = marker == null ? "" : message[(marker.Index + marker.Length)..].Trim();
        var sent = LaneFile + ".replied";
        if (reply.Length > 0 && Files.Read(sent) != Hash(reply))
        {
            var r = await MetaRun(["lane-reply", "--stdin"], reply + "\n").ConfigureAwait(false);
            if (r.ExitCode == 0)
            {
                _ = Files.Save(sent, Hash(reply));
            }
            else
            {
                Trace("lane-reply-failed");
                _ = Fail(string.Create(CultureInfo.InvariantCulture, $"lane-reply-exit-{r.ExitCode}"));
            }
        }
        if (_event.Event == AfterAgentResponse)
        {
            return Allow;
        }

        return await CheckLaneStop(sent, marker == null && !string.IsNullOrWhiteSpace(message)).ConfigureAwait(false);
    }

    private async Task<HookDecision> CheckLaneStop(string sent, bool missingMarker)
    {
        var owed = LaneFile + ".owed";
        var result = await MetaRun(_event.StopHookActive ? ["lane-stop-check", "--stop-hook-active"] : ["lane-stop-check"]).ConfigureAwait(false);
        if (result.ExitCode == 0)
        {
            Files.Remove(owed);
        }

        if (result.ExitCode == 1 && Files.Read(owed) != Hash(result.Stdout + result.Stderr))
        {
            Files.Remove(sent);
            _ = Files.Save(owed, Hash(result.Stdout + result.Stderr));
        }
        if (result.ExitCode == 1 && missingMarker)
        {
            Trace("reply-unmarked");
            return Block("Your last answer has no line starting REPLY TO META:, so meta did not get it. "
                + "End the turn with REPLY TO META: <reply>.\n" + result.Stdout + result.Stderr);
        }

        if (result.ExitCode is not (0 or 1))
        {
            Trace("lane-stop-check-failed");
        }

        return StopResult(result, "lane-stop-check");
    }

}
