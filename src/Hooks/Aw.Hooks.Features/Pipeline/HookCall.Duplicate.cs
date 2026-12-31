using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Pipeline;

internal sealed partial class HookCall
{

    internal HookDecision Duplicate()
    {
        if (State.Length == 0 || Sid.Length == 0 || !Tokens.OneOf(Tool, "Bash", "Write", "apply_patch"))
        {
            return Allow;
        }

        var (text, path) = Candidate();
        if (text.Length == 0 || Env("AW_POLICY_DUPLICATE_SCRIPT_1_MODE") == "off")
        {
            return Allow;
        }

        var catalog = Catalog();
        if (catalog.Count == 0)
        {
            return Fail("no-catalog");
        }

        return CheckCatalog(catalog, text, path);
    }

    private HookDecision CheckCatalog(List<JsonObject> catalog, string text, string path)
    {
        var best = 0;
        JsonObject? entry = null;
        var run = "";
        foreach (var item in catalog)
        {
            if (item["run"]?["argv"] is not JsonArray argv || argv.Count == 0)
            {
                continue;
            }

            var exe = argv[0]?.ToString().Split('/')[^1] ?? "";
            if (path.Length > 0 && path.Split('/')[^1].Split('.')[0] == exe.Split('.')[0])
            {
                return Allow;
            }

            if (text.Contains(exe, StringComparison.Ordinal))
            {
                continue;
            }

            var (score, invocation) = Score(item, argv, text);
            if (score <= best)
            {
                continue;
            }

            best = score;
            entry = item;
            run = invocation;
        }
        return entry == null ? Allow : Suggest(entry, run, text);
    }

    private (string, string) Candidate()
    {
        if (Tool == "Bash")
        {
            if (!Matches(Command, @"(?s)<<|(while|until).*sleep|sleep.*(while|until)|(>|tee).*\.(sh|bash|py)\b"))
            {
                return ("", "");
            }

            if (Matches(Command, @"^\s*(cd\s+\S+\s*&&\s*)?(git(\s+-C\s+\S+)?\s+(commit|tag)|gh\s+(pr|issue|release)\s+(create|comment|edit|review))\b"))
            {
                return ("", "");
            }

            return (Clip(Command, 65536), "");
        }
        return FileCandidate();
    }

    private (string, string) FileCandidate()
    {
        var path = (Args["file_path"] ?? Args["path"] ?? Args["target_file"])?.ToString() ?? "";
        var text = (Args["content"] ?? Args["contents"] ?? Args["text"])?.ToString() ?? "";
        if (Tool == "apply_patch")
        {
            var patch = Args.Select(p => p.Value?.ToString()).FirstOrDefault(s => s?.Contains("*** Add File:", StringComparison.Ordinal) == true) ?? "";
            path = Capture(patch, @"\*\*\* Add File: ([^\n]+)");
            text = patch.Replace("\n+", "\n", StringComparison.Ordinal);
        }
        return Matches(path, @"\.(sh|bash|py|mjs|js)$") || text.StartsWith("#!", StringComparison.Ordinal) ? (Clip(text, 65536), path) : ("", "");
    }

    private List<JsonObject> Catalog()
    {
        var root = Files.Physical(Cwd);
        while (root.Length > 1 && !Files.Exists(root + "/.agentic-workflow/commands.json"))
        {
            root = root[..Math.Max(0, root.LastIndexOf('/'))];
        }

        var repo = root + "/.agentic-workflow/commands.json";
        var toolkit = Env("AW_COMMANDS_TOOLKIT", State + "/bin/cs/current/commands.json");
        var key = Hash(repo + Files.Stamp(repo).ToString(CultureInfo.InvariantCulture) + toolkit + Files.Stamp(toolkit).ToString(CultureInfo.InvariantCulture));
        var index = State + "/duplicate-script/index-" + key + ".json";
        var entries = Parse(Files.Read(index))?["entries"] as JsonArray;
        if (entries == null)
        {
            entries = [];
            foreach (var file in new[] { repo, toolkit })
            {
                if (Parse(Files.Read(file))?["entries"] is not JsonArray items)
                {
                    continue;
                }

                foreach (var entry in items)
                {
                    entries.Add(entry?.DeepClone());
                }
            }
            if (entries.Count > 0)
            {
                _ = Files.Save(index, new JsonObject { ["entries"] = entries }.ToJsonString());
            }
        }
        return [.. entries.OfType<JsonObject>().DistinctBy(o => Field(o, "id"), StringComparer.Ordinal)];
    }

    private static (int, string) Score(JsonObject entry, JsonArray argv, string text)
    {
        var low = " " + Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9-]+", " ", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) + " ";
        var terms = entry["terms"] as JsonArray ?? [];
        var score = terms.Count(t => low.Contains(" " + t?.ToString() + " ", StringComparison.Ordinal));
        if (entry["detect"] is not JsonObject detect || detect["all"] is not JsonArray all
            || !all.All(r => Matches(text, "(?i)" + r?.ToString())))
        {
            return (score >= 3 ? score : 0, "");
        }

        var run = string.Join(' ', argv.Select(a => a?.ToString()));
        foreach (var param in entry["params"] as JsonArray ?? [])
        {
            var name = Field(param, "name");
            var value = Capture(text, "(?i)" + Field(detect["params"], name));
            if (value.Length == 0 && Field(param, "required") == "true")
            {
                return (50, "");
            }

            if (!Matches(value, "^[a-zA-Z0-9_./:=@%+,-]*$"))
            {
                return (50, "");
            }

            run = run.Replace("{" + name + "}", value, StringComparison.Ordinal);
        }
        return (100, run);
    }

    private HookDecision Suggest(JsonObject entry, string run, string text)
    {
        var file = State + "/duplicate-script/" + Sid + ".json";
        var row = Parse(Files.Read(file)) ?? Parse("""{"version":1,"policy":"duplicate-script/1","advised":{},"exceptions":[],"counters":{"denies":0,"wouldDeny":0,"exceptions":0,"deduped":0,"suggestions":0,"advisories":0,"notInstalled":0}}""") ?? [];
        row["session"] = Sid;
        row["provider"] = Env("AW_PROVIDER", ProviderKindNames.ToWireName(_event.Provider));
        row["updatedAt"] = Timestamp;
        if (row["counters"] is not JsonObject counters || row["advised"] is not JsonObject advised)
        {
            return Allow;
        }

        var id = Field(entry, "id");
        var reason = Capture(text, @"#\s*aw-dup-ok:([^\n]*)").Trim();
        HookDecision result;
        if (reason.Length > 0 && row["exceptions"] is JsonArray list)
        {
            list.Add((JsonNode)new JsonObject { ["id"] = id, ["tool"] = Tool, ["at"] = Timestamp, ["reason"] = Clip(reason, 200) });
            if (list.Count > 50)
            {
                list.RemoveAt(0);
            }

            Inc(counters, "exceptions");
            result = Allow;
        }
        else
        {
            result = Suggestion(entry, run, counters, advised, text.Contains("aw-dup-ok:", StringComparison.Ordinal));
        }

        _ = Files.Save(file, row.ToJsonString());
        return result;
    }

    private HookDecision Suggestion(JsonObject entry, string run, JsonObject counters, JsonObject advised, bool mark)
    {
        var id = Field(entry, "id");
        var purpose = Field(entry, "purpose");
        var exe = entry["run"]?["argv"]?[0]?.ToString() ?? "";
        var installed = Files.Executable(exe);
        if (!installed || run.Length == 0)
        {
            var key = installed ? id : "ni:" + id;
            if (advised.ContainsKey(key)) { Inc(counters, "deduped"); return Allow; }
            advised[key] = Timestamp;
            Inc(counters, installed ? "advisories" : "notInstalled");
            var hint = installed ? $"`aw-commands show {id}`. Shown once per session." : $"`{exe}` is not on PATH. {entry["prerequisites"]?[0]}";
            return Note($"duplicate-script: `{id}` may already do this ({purpose}): {hint}");
        }
        return SuggestCommand(id, purpose, run, counters, mark);
    }

    private HookDecision SuggestCommand(string id, string purpose, string run, JsonObject counters, bool mark)
    {
        var message = $"duplicate-script: this script redoes `{id}` ({purpose}). Run it instead: `{run}` (`aw-commands show {id}`). If it can't do what you need, add `# aw-dup-ok: <why>` and go on.";
        if (mark)
        {
            message += " An exception needs a reason after the colon.";
        }

        var block = Env("AW_POLICY_DUPLICATE_SCRIPT_1_MODE") == "block";
        var provider = Env("AW_PROVIDER", ProviderKindNames.ToWireName(_event.Provider));
        if ((provider == "codex" && Tool == "apply_patch") || (provider == "cursor" && Tool == "Write"))
        {
            message += $" Block mode gives advice only for {Tool} on {provider} until a probe captures its payload.";
            block = false;
        }
        Inc(counters, "suggestions");
        Inc(counters, block ? "denies" : "wouldDeny");
        return block ? Block("duplicate-script: blocked (policy duplicate-script/1, block mode).\n" + message) : Note(message);
    }

    internal HookDecision Context()
    {
        if (Sid.Length == 0 || _event.TranscriptPath is not { Length: > 0 } path || Files.Read(path) is not { } text)
        {
            return Allow;
        }

        var dir = Env("AW_CONTEXT_GUARD_DIR", State + "/context-guard");
        var size = Env("AW_CONTEXT_GUARD_STATE_DIR", State + "/context-guard/state") + "/" + Sid + ".size";
        _ = int.TryParse(Files.Read(size), CultureInfo.InvariantCulture, out var last);
        var bytes = Encoding.UTF8.GetByteCount(text);
        if (bytes - last < Budget("AW_CONTEXT_GUARD_GROWTH_GATE_BYTES", 20000))
        {
            return Allow;
        }

        _ = Files.Save(size, bytes.ToString(CultureInfo.InvariantCulture));
        var limit = Number(Parse(Files.Read(dir + "/config.json")), "thresholdTokens");
        if (limit <= 0)
        {
            limit = 200000;
        }

        var usage = text.Split('\n').Reverse().Select(Parse).Select(r => r?["message"]?["usage"] ?? r?["payload"]?["info"]?["last_token_usage"]).FirstOrDefault(u => u != null);
        var tokens = Number(usage, "input_tokens") + Number(usage, "cache_read_input_tokens") + Number(usage, "cache_creation_input_tokens");
        if (tokens < limit)
        {
            return Allow;
        }

        var row = new JsonObject { ["ts"] = Timestamp, ["agentId"] = Input["agent_id"]?.DeepClone(), ["sessionId"] = Sid, ["tokens"] = tokens };
        _ = Files.Append(dir + "/fires.jsonl", row.ToJsonString());
        return Note(string.Create(CultureInfo.InvariantCulture, $"This session's context is now ~{tokens} tokens (past the {limit}-token guard). Consider writing a handoff digest to {Env("AW_DIGEST_DIR", State + "/digests")}/<task-slug>.md."));
    }

}
