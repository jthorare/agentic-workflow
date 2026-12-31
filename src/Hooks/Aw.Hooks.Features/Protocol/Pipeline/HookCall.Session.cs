using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;
using static Aw.Hooks.Core.Model.HookEventKind;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string Timestamp => Now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    private string Names => Env("AW_TEAMMATE_NAMES_FILE", State + "/judge/teammate-names.jsonl");
    private static string Hash(string value) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static int Number(JsonNode? node, string key) => int.TryParse(Field(node, key), CultureInfo.InvariantCulture, out var n) ? n : 0;

    internal HookDecision Winch() { Files.Notify(); return Allow; }

    internal HookDecision Retention()
    {
        if (State.Length == 0)
        {
            return Allow;
        }

        Files.Prune();
        var rows = Files.Read(Env("AW_LOG_DIR", State + "/logs") + "/failopen.log");
        if (rows == null)
        {
            return Allow;
        }

        var count = rows.Split('\n').TakeLast(101).Count(s => Parse(s) is { } row && Field(row, "event") == "HOOK-FAILOPEN"
            && DateTimeOffset.TryParse(Field(row, "ts"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when)
            && Now - when < TimeSpan.FromDays(1));
        return count < 3 ? Allow
            : Text(string.Create(CultureInfo.InvariantCulture, $"aw-hook: {count} recent hook failures in the last 24h. Check logs/failopen.log."));
    }

    internal HookDecision Probe()
    {
        var dir = Env("AW_PROBE_DIR", State + "/probe");
        var eventName = Event;
        if (_event.Provider != ProviderKind.Claude)
        {
            dir += "/" + ProviderKindNames.ToWireName(_event.Provider);
            if (Matches(_event.RawEventName, @"^[A-Za-z][A-Za-z0-9_-]{0,63}\z"))
            {
                eventName = _event.RawEventName;
            }
        }

        var text = Env("AW_PROBE_RAW_UNREDACTED") == "1" ? _event.CanonicalJson : _runtime.Scrubber.Scrub(_event.CanonicalJson);
        var row = new JsonObject { ["ts"] = Timestamp, ["event"] = eventName, ["input"] = _event.InputFailOpenLogged ? null : Parse(text) };
        if (_event.InputFailOpenLogged)
        {
            row["parse_error"] = true;
        }

        _ = Files.Append(dir + "/" + eventName + ".jsonl", row.ToJsonString());
        return Allow;
    }

    internal HookDecision TurnOrigin()
    {
        Files.PruneSessions();
        if (Sid.Length == 0 || Matches(_event.Prompt ?? "", @"^(<teammate-message|Another Claude session sent a message)"))
        {
            return Allow;
        }

        var path = Sessions + "/" + Sid + ".json";
        if (!Files.Exists(path))
        {
            return Allow;
        }

        using var lease = Files.Acquire(path + ".lock", 250);
        if (lease != null && Parse(Files.Read(path)) is { } row && row.Remove("auto_continued_at"))
        {
            _ = Files.Save(path, row.ToJsonString());
        }

        return Allow;
    }

    internal HookDecision Teammate()
    {
        var name = Field(Args, "name");
        if (name.Length > 0 && Sid.Length > 0)
        {
            _ = Files.Append(Names, new JsonObject { ["ts"] = Timestamp, ["sessionId"] = Sid, ["name"] = name }.ToJsonString());
        }

        return Allow;
    }

    internal async Task<HookDecision> Evolution()
    {
        var worker = State + "/bin/cs/current/aw-evolution";
        if (Env("AW_EVOLUTION_DISABLE") != "1" && Files.Exists(worker))
        {
            _ = await Run("python3", ["-I", "-B", worker, "record-agy"], _event.CanonicalJson).ConfigureAwait(false);
        }

        return Allow;
    }

    internal HookDecision Fleet()
    {
        if (Env("AW_FLEET_DISABLE") == "1" || Sid.Length == 0 || string.IsNullOrEmpty(_event.WorkingDirectory))
        {
            return Allow;
        }

        if (!HookEventKindNames.TryParseAny(_event.RawEventName, out _) || !char.IsAsciiLetterOrDigit(Sid[0]))
        {
            return Allow;
        }

        var provider = Env("AW_HOOK_PROVIDER", ProviderKindNames.ToWireName(_event.Provider));
        if (provider == "claude")
        {
            provider = "claude-code";
        }

        if (!Tokens.OneOf(provider, "claude-code", "codex", "cursor", "antigravity"))
        {
            return Allow;
        }

        return UpdateFleet(provider);
    }

    private HookDecision UpdateFleet(string provider)
    {
        var dir = Env("AW_FLEET_DIR", State + "/fleet") + "/" + provider;
        var path = dir + "/" + Sid + ".json";
        if (provider == "codex" && !Files.Exists(path) && string.IsNullOrEmpty(_event.TranscriptPath))
        {
            return Allow;
        }

        if (_event.Event == Notification && !Tokens.OneOf(Field(Input, "notification_type"), "elicitation_dialog", "idle_prompt"))
        {
            return Allow;
        }

        using var lease = Files.Acquire(dir + "/", 500);
        if (lease == null)
        {
            return Allow;
        }

        return TransitionFleet(provider, dir, path);
    }

    private HookDecision TransitionFleet(string provider, string dir, string path)
    {
        var old = Parse(Files.Read(path));
        var previous = Field(old, "state");
        if (_event.Event is PreToolUse or PostToolUse)
        {
            if (previous == "running" && old != null)
            {
                return RefreshTool(old, path);
            }

            if (_event.Event == PreToolUse && Files.Exists(path))
            {
                return Allow;
            }
        }

        var state = FleetState(previous, provider);
        if (state == "")
        {
            return Allow;
        }

        return WriteFleet(provider, state, dir, path);
    }

    private HookDecision RefreshTool(JsonObject row, string path)
    {
        if (Matches(Tool, @"^[A-Za-z0-9_.:-]{1,64}$"))
        {
            var at = Now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            row["event"] = Event;
            row["tool"] = Tool;
            row["at"] = at;
            row["toolAt"] = at;
            _ = Files.Save(path, row.ToJsonString() + "\n");
        }

        return Allow;
    }

    private HookDecision WriteFleet(string provider, string state, string dir, string path)
    {
        var at = Now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var row = new JsonObject { ["schema"] = 1, ["provider"] = provider, ["sessionId"] = Sid, ["event"] = Event, ["state"] = state };
        if (state == "asking")
        {
            row["reason"] = _event.Event == Notification ? "input" : "approval";
        }

        if (_event.Event is PreToolUse or PostToolUse or PermissionRequest && Matches(Tool, @"^[A-Za-z0-9_.:-]{1,64}$"))
        {
            row["tool"] = Tool;
            if (_event.Event != PermissionRequest)
            {
                row["toolAt"] = at;
            }
        }
        row["at"] = at;
        row["cwd"] = Cwd;
        row["transcript"] = string.IsNullOrEmpty(_event.TranscriptPath) ? null : _event.TranscriptPath;
        var (pid, ticks) = Files.Agent(provider);
        row["agentPid"] = pid;
        row["agentStartTicks"] = ticks;
        row["env"] = FleetEnv();
        if (!Files.Exists(dir + "/.aw-fleet"))
        {
            _ = Files.Save(dir + "/.aw-fleet", "");
        }

        _ = Files.Save(path, row.ToJsonString() + "\n");
        return Allow;
    }

    private string FleetState(string old, string provider) => _event.Event switch
    {
        SessionStart when provider == "claude-code" && Field(Input, "source") == "compact" => Tokens.OneOf(old, "idle", "asking", "running") ? "" : "running",
        SessionStart or Stop => "idle",
        SessionEnd => "ended",
        UserPromptSubmit => "running",
        Notification => Field(Input, "notification_type") == "idle_prompt" ? "idle" : "asking",
        PermissionRequest => "asking",
        PostToolUse when old == "asking" => "running",
        PreToolUse => "running",
        PostToolUseFailure or SubagentStart or SubagentStop or TeammateIdle or AfterAgentResponse or BeforeMcpExecution or PreInvocation => "",
        _ => "",
    };

    private JsonObject FleetEnv()
    {
        var env = new JsonObject();
        foreach (var key in new[] { "REX_BLOCK", "AW_META_TEAM", "AW_META_LANE", "TERM_PROGRAM" })
        {
            var value = Env(key);
            var pattern = key switch
            {
                "REX_BLOCK" => "^[A-Za-z0-9][A-Za-z0-9_.:-]{0,127}$",
                "TERM_PROGRAM" => "^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$",
                _ => "^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$",
            };
            if (Matches(value, pattern) && !value.Contains("..", StringComparison.Ordinal))
            {
                env[key] = value;
            }
        }
        return env;
    }

}
