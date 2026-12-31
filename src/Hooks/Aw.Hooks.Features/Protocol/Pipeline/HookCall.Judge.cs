using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;
using static Aw.Hooks.Core.Model.HookEventKind;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string JudgeDir => State + "/judge/limits";

    private IDisposable? Slot()
    {
        for (var i = 0; i < 4; i++)
        {
            var slot = Files.Acquire(string.Create(CultureInfo.InvariantCulture, $"{JudgeDir}/slot-{i}.lock"), 0);
            if (slot != null)
            {
                return slot;
            }
        }
        return null;
    }

    private async Task<ProcessRunResult> Judge(string[] args, JsonObject? data = null, int ms = 4000)
    {
        var unavailable = new ProcessRunResult(75, "", "", 0, 0);
        if (State.Length == 0)
        {
            return unavailable;
        }

        using var slot = Slot();
        var path = JudgeDir + "/breaker.json";
        if (slot == null || CircuitOpen(Parse(Files.Read(path))))
        {
            return unavailable;
        }

        var r = await Run(Env("AW_JUDGE_BIN", "judge"), args, data?.ToJsonString(), ms,
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["AW_SESSION_ID"] = Sid }).ConfigureAwait(false);
        using var writer = Files.Acquire(path + ".lock", 100);
        if (writer != null)
        {
            RecordTimeout(path, r.TimedOut);
        }

        if (r.TimedOut)
        {
            _ = Fail("timeout");
        }

        return r;
    }

    private bool CircuitOpen(JsonObject? state) => long.TryParse(Field(state, "until"), CultureInfo.InvariantCulture, out var until)
        && Now.ToUnixTimeSeconds() < until;

    private void RecordTimeout(string path, bool timeout)
    {
        var prior = Parse(Files.Read(path));
        if (CircuitOpen(prior))
        {
            return;
        }

        if (!timeout) { if (prior != null) { Files.Remove(path); } return; }
        var count = Number(prior, "timeouts") + 1;
        var row = new JsonObject { ["timeouts"] = count % 3, ["until"] = count >= 3 ? Now.ToUnixTimeSeconds() + 30 : 0 };
        _ = Files.Save(path, row.ToJsonString());
    }

    private void Attach(JsonObject data, string text)
    {
        if (!text.Contains('/', StringComparison.Ordinal))
        {
            return;
        }

        Attach(data, Files.Images(Cwd, text));
    }

    private static void Attach(JsonObject data, IReadOnlyList<string> images)
    {
        if (images.Count == 0)
        {
            return;
        }

        data["images"] = new JsonArray([.. images.Select(s => (JsonNode?)s)]);
        data["imagesBestEffort"] = true;
    }

    internal async Task<HookDecision> Health()
    {
        if (!Files.Executable(Env("AW_JUDGE_BIN", "judge")))
        {
            return Text("judge: not found on PATH");
        }

        var result = await Judge(["health"]).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            return Text("judge: health check failed");
        }

        var row = Parse(result.Stdout);
        return Field(row, "status") == "degraded"
            ? Text(string.Create(CultureInfo.InvariantCulture,
                $"judge: degraded — {Number(row, "failures24h")} failures in the last 24h. Run: judge health"))
            : Allow;
    }

    internal async Task<HookDecision> Sort()
    {
        var prompt = _event.Prompt ?? "";
        if (string.IsNullOrWhiteSpace(prompt)
            || Matches(prompt, @"^\s*(/|<teammate-message|<system-|<task-notification|Another Claude session sent a message)"))
        {
            return Allow;
        }

        var data = new JsonObject { ["prompt"] = prompt, ["sessionId"] = Sid };
        Attach(data, prompt);
        var result = await Judge(["prompt-sort"], data, Budget("AW_PROMPT_SORT_BUDGET_MS", 4000)).ConfigureAwait(false);
        return result.ExitCode == 0 ? Text(Field(Parse(result.Stdout), "context")) : Allow;
    }

    private static readonly string[] _fileFields = ["file_path", "notebook_path", "path", "target_file"];

    internal async Task<HookDecision> Scope()
    {
        var id = Field(Input, "tool_use_id");
        if (id.Length == 0)
        {
            return Fail("field-missing");
        }

        var prompt = Field(Args, "prompt");
        var type = Field(Args, "subagent_type");
        var goal = Field(Args, "description");
        var data = new JsonObject
        {
            ["agentType"] = type,
            ["goal"] = goal,
            ["acceptanceCriteria"] = prompt,
            ["proofCommand"] = prompt,
            ["skillInternal"] = Args["skill_internal"]?.DeepClone() ?? false,
        };
        Attach(data, goal + "\n" + prompt);
        var r = await Judge(["brief-scope"], data).ConfigureAwait(false);
        if (r.ExitCode != 0)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"judge-exit-{r.ExitCode}"));
        }

        var result = Parse(r.Stdout);
        if (result == null)
        {
            return Fail("judge-output-unparsable");
        }

        return await ScopeDecision(result, id, type, goal, prompt).ConfigureAwait(false);
    }

    private async Task<HookDecision> ScopeDecision(JsonObject result, string id, string type, string goal, string prompt)
    {
        switch (Field(result, "decision"))
        {
            case "ready":
                var save = new JsonObject
                {
                    ["toolUseId"] = id,
                    ["sessionId"] = Sid,
                    ["promptId"] = Field(Input, "prompt_id"),
                    ["dispatchName"] = Args["name"]?.DeepClone(),
                    ["subagentType"] = type,
                    ["goal"] = goal,
                    ["acceptanceCriteria"] = prompt,
                    ["proofCommand"] = prompt,
                };
                _ = await Judge(["brief", "save"], save).ConfigureAwait(false);
                return Allow;
            case "missing": return Block("Dispatch brief is missing a goal or acceptance criteria — add both to the prompt before dispatching.");
            case "needs_design": return Block("This dispatch needs a design decision first — send it to the user instead of dispatching.");
            case "": return Fail("judge-decision-missing");
            default: return Fail("judge-decision-unknown");
        }
    }

    private bool Named(string type) => (Files.Read(Names) ?? "").Split('\n').Any(s => Field(Parse(s), "name") == type);

    internal async Task<HookDecision> MapAgent()
    {
        var id = Field(Input, "agent_id");
        var type = Field(Input, "agent_type");
        if (!SafeId.TryFrom(id, out _) || type.Length is 0 or > 128)
        {
            return Allow;
        }

        var result = await Judge(Named(type)
            ? ["brief", "map-by-name", type]
            : ["brief", "map-by-dispatch", Sid, Field(Input, "prompt_id"), type]).ConfigureAwait(false);
        if (result.Stdout.Trim() is { Length: > 0 and <= 128 } key)
        {
            _ = await Judge(["brief", "set-agent-id", key, id]).ConfigureAwait(false);
        }

        return Allow;
    }

    internal async Task<HookDecision> Trait()
    {
        var args = new List<string> { "trait-check" };
        if (_event.Event == Stop)
        {
            if (_event.StopHookActive)
            {
                return Allow;
            }

            args.Add("--stop");
        }
        else
        {
            if (!Matches(Tool, "(?i)edit|write|patch|replace"))
            {
                return Allow;
            }

            args.Add("--edit");
            AddTraitFiles(args);
            if (args.Count == 2)
            {
                return Allow;
            }
        }
        if (Sid.Length > 0)
        {
            args.AddRange(["--session", Sid]);
        }

        var r = await Judge([.. args]).ConfigureAwait(false);
        return r.ExitCode switch
        {
            0 => Allow,
            2 => Block(r.Stderr),
            3 => Fail("jev-unavailable"),
            127 => Fail("judge-missing"),
            _ => Fail(string.Create(CultureInfo.InvariantCulture, $"judge-exit-{r.ExitCode}")),
        };
    }

    private void AddTraitFiles(List<string> args)
    {
        var files = _fileFields.Select(k => Field(Args, k));
        var paths = Args.SelectMany(k => (k.Value?.ToString() ?? "").Split('\n'))
            .Where(line => Matches(line, @"^\*\*\* (Add File|Update File|Move to): "))
            .Select(line => line[(line.IndexOf(':', StringComparison.Ordinal) + 2)..]);
        foreach (var path in files.Concat(paths).Distinct(StringComparer.Ordinal).Where(p => p.Length is > 0 and < 4096))
        {
            args.AddRange(["--file", path]);
        }
    }
}
