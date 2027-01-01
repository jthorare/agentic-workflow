using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Hooks.Core.Model;
using static Aw.Hooks.Core.Model.HookEventKind;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private const string RetryPolicy = "retry-guard/1";
    private static string Iso(long seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    private static void Inc(JsonObject obj, string name) => obj[name] = Number(obj, name) + 1;
    private static string Clip(string s, int limit) => s[..Math.Min(s.Length, limit)];

    internal HookDecision Retry()
    {
        if (Sid.Length == 0 || State.Length == 0 || Tool.Length == 0 || _event.IsInterrupt)
        {
            return Allow;
        }

        var file = State + "/retry-guard/" + Sid + ".json";
        var failed = _event.Event == PostToolUseFailure || _event.ToolFailed || Field(Input, "aw_tool_failed") == "true";
        if (!failed && !Files.Exists(file))
        {
            return Allow;
        }

        // Lock the directory inode. Replacing the JSON must not replace the inode being locked.
        using var lease = Files.Acquire(State + "/retry-guard/", 2000);
        if (lease == null)
        {
            return Fail("state-write");
        }

        return UpdateRetry(file, failed);
    }

    private HookDecision UpdateRetry(string file, bool failed)
    {
        var row = Parse(Files.Read(file));
        if (row == null && !failed) { Files.Remove(file); return Fail("state-unreadable"); }
        if (Number(row, "version") != 1 || Field(row, "policy") != RetryPolicy)
        {
            if (!failed)
            {
                return Allow;
            }

            row = NewRetry();
        }
        if (row?["problems"] is not JsonObject problems || row["counters"] is not JsonObject counters)
        {
            return Fail("state-unreadable");
        }

        return RecordRetry(file, row, problems, counters, failed);
    }

    private HookDecision RecordRetry(string file, JsonObject row, JsonObject problems, JsonObject counters, bool failed)
    {
        var marker = Regex.Match(Command, @"\s+#\s*aw-retry:\s*(?<why>[^\n]*)$",
            RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
        if (marker.Success)
        {
            Args["command"] = Command[..marker.Index];
        }

        var hash = RetryHash();
        var old = problems[hash] as JsonObject;
        var now = long.TryParse(Env("AW_RETRY_GUARD_NOW"), CultureInfo.InvariantCulture, out var epoch) ? epoch : Now.ToUnixTimeSeconds();
        var decision = Allow;
        if (failed) { problems[hash] = Problem(hash, old, now); Inc(counters, "failures"); }
        else if (old == null)
        {
            return Allow;
        }
        else if (_event.Event == PostToolUse || Resolved(old))
        {
            Clear(problems, counters, hash, old);
        }
        else if (marker.Groups["why"].Value.Trim() is { Length: > 0 } reason)
        {
            RecordOverride(row, counters, hash, Field(old, "kind"), (reason, now));
        }
        else
        {
            decision = Gate(old, counters, now, marker.Success);
        }

        row["updatedAt"] = Iso(now);
        return Files.Save(file, row.ToJsonString()) ? decision : Fail("state-write");
    }

    private string RetryHash()
    {
        if (Tool == "Bash")
        {
            _ = Args.Remove("description");
            if (Field(Args, "working_directory") == Cwd)
            {
                _ = Args.Remove("working_directory");
            }
        }

        return Hash(Tool + "\n" + Canonical(Args));
    }

    private static void RecordOverride(JsonObject row, JsonObject counters, string hash, string kind, (string Reason, long Now) detail)
    {
        var (reason, now) = detail;
        if (row["overrides"] is not JsonArray items)
        {
            return;
        }

        items.Add((JsonNode)new JsonObject { ["hash"] = hash, ["kind"] = kind, ["reason"] = Clip(reason, 200), ["at"] = Iso(now) });
        if (items.Count > 50)
        {
            items.RemoveAt(0);
        }

        Inc(counters, "overrides");
    }

    private static readonly JsonSerializerOptions _compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Canonical(JsonNode? node) => node switch
    {
        JsonObject obj => "{" + string.Join(',', obj.OrderBy(k => k.Key, StringComparer.Ordinal)
            .Select(k => Canonical((JsonNode)k.Key) + ":" + Canonical(k.Value))) + "}",
        JsonArray list => "[" + string.Join(',', list.Select(Canonical)) + "]",
        null => "null",
        _ => node.ToJsonString(_compact),
    };

    private JsonObject NewRetry()
    {
        var state = Parse("""{"version":1,"policy":"retry-guard/1","problems":{},"overrides":[],"counters":{"failures":0,"denies":0,"wouldDeny":0,"advisories":0,"overrides":0,"cleared":0,"clearedAfterChange":0}}""") ?? [];
        state["session"] = Sid;
        state["provider"] = Env("AW_PROVIDER", ProviderKindNames.ToWireName(_event.Provider));
        return state;
    }

    private static void Clear(JsonObject problems, JsonObject counters, string hash, JsonObject old)
    {
        _ = problems.Remove(hash);
        Inc(counters, "cleared");
        if (Number(old, "denies") + Number(old, "advisories") + Number(old, "wouldDeny") > 0)
        {
            Inc(counters, "clearedAfterChange");
        }
    }

    private string AuthStamp(string host)
    {
        if (host != "github.com")
        {
            return "";
        }

        var stamp = Files.Stamp(Env("GH_CONFIG_DIR", Home + "/.config/gh") + "/hosts.yml");
        return stamp == 0 ? "" : stamp.ToString(CultureInfo.InvariantCulture);
    }

    private string InputStamp()
    {
        var words = Command.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Concat(["Makefile", "makefile", "GNUmakefile", "package.json", "Cargo.toml", "go.mod",
                "pyproject.toml", "setup.py", "CMakeLists.txt", "build.gradle", "pom.xml"]);
        return string.Concat(words.Where(w => w.Length < 1024).Select(w => Resolve(Cwd, w.Trim('\'', '"'))).Distinct(StringComparer.Ordinal)
.Where(p => Files.Stamp(p) > 0).Order(StringComparer.Ordinal).Select(p => p + " " + Files.Stamp(p).ToString(CultureInfo.InvariantCulture) + ";"));
    }

    private bool Resolved(JsonObject row) => Field(row, "kind") switch
    {
        "missing-exe" => Files.Executable(Field(row, "resource")),
        "missing-path" => Files.Exists(Field(row, "resource")),
        "auth-expired" => Field(row, "authStamp").Length > 0 && Field(row, "authStamp") != AuthStamp(Field(row, "resource")),
        "bad-args" => Field(row, "inputStamp").Length > 0 && Field(row, "inputStamp") != InputStamp(),
        _ => false,
    };

    private static int WaitSeconds(int n) => Math.Min(300, 30 << Math.Clamp(n - 1, 0, 4));

    private HookDecision Gate(JsonObject row, JsonObject counters, long now, bool marker)
    {
        var res = Field(row, "resource");
        var n = Number(row, "failures");
        var deny = true;
        string message;
        switch (Field(row, "kind"))
        {
            case "missing-exe": message = $"`{res}` is not installed. Install it or use another command."; break;
            case "missing-path": message = $"`{res}` does not exist. Create it or fix the path."; break;
            case "auth-expired":
                deny = Number(row, "denies") + Number(row, "wouldDeny") == 0 && string.CompareOrdinal(Iso(now - 600), Field(row, "lastAt")) < 0;
                message = res == "github.com" ? "Refresh credentials with `gh auth login`." : $"Refresh credentials for {res}.";
                break;
            case "bad-args": deny = Tool == "Bash"; message = $"Change the arguments (check `{Field(row, "exe")} --help`) before running it again."; break;
            case "transient" when string.CompareOrdinal(Iso(now), Field(row, "retryAfter")) < 0:
                deny = false;
                message = string.Create(CultureInfo.InvariantCulture, $"Network or server error. Please wait {WaitSeconds(n)} s before repeating it.");
                break;
            case "unknown" when n >= 3:
                deny = false;
                message = string.Create(CultureInfo.InvariantCulture, $"This exact call failed {n} times. Change the arguments or inputs.");
                break;
            default: return Allow;
        }
        return ApplyGate(row, counters, deny, message, marker);
    }

    private string RetryMode() => PolicyMode("retry-guard/1");

    private HookDecision ApplyGate(JsonObject row, JsonObject counters, bool deny, string message, bool marker)
    {
        var key = !deny ? "advisories" : RetryMode() == "block" ? "denies" : "wouldDeny";
        Inc(row, key);
        Inc(counters, key);
        message = "retry-guard: " + message;
        if (deny && Tool == "Bash")
        {
            message += " To repeat it on purpose, end the command with `# aw-retry: <reason>`.";
        }

        if (marker)
        {
            message += " An override needs a reason after the colon.";
        }

        return key == "denies" ? Block(message) : Note(message);
    }

}
