using System.Text.Json.Nodes;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    internal async Task<HookDecision> Annotate()
    {
        var id = Field(Input, "tool_use_id");
        if (!SafeId.TryFrom(id, out _))
        {
            return Allow;
        }

        var response = Input["tool_response"];
        if (!Tokens.OneOf(Field(response, "status"), "", "completed"))
        {
            return Allow;
        }

        var text = response is JsonValue ? response.ToString() : Field(response, "result");
        if (response is JsonObject obj && obj["content"] is JsonArray parts)
        {
            text = string.Join('\n', parts.Where(p => Field(p, "type") == "text").Select(p => Field(p, "text")));
        }

        if (text.Length == 0)
        {
            return Allow;
        }

        var r = await Judge(["brief", "get", id]).ConfigureAwait(false);
        var acceptance = Field(Parse(r.Stdout), "acceptanceCriteria");
        if (acceptance.Length == 0)
        {
            return Allow;
        }

        var quote = acceptance.Length > 120 ? acceptance[..120] + "..." : acceptance;
        quote = quote.Replace('\n', ' ');
        return text.Contains(acceptance[..Math.Min(40, acceptance.Length)], StringComparison.OrdinalIgnoreCase)
            ? Note($"Brief acceptance criteria plausibly met: \"{quote}\".")
            : Note($"Brief acceptance criteria NOT clearly addressed in the final message: \"{quote}\". Verify before treating this as done.");
    }

    private (string Text, string? Transcript) LastMessage()
    {
        var text = _event.LastAssistantMessage ?? "";
        var transcript = _event.TranscriptPath is { Length: > 0 } path ? Files.Read(path) : null;
        if (transcript == null)
        {
            if (!string.IsNullOrEmpty(_event.TranscriptPath))
            {
                _ = Fail("transcript-unreadable");
            }

            return (text, null);
        }

        var line = transcript.Split('\n').LastOrDefault(s => Matches(s, @"""type""\s*:\s*""assistant"""));
        if (line == null)
        {
            _ = Fail("no-assistant-line");
        }
        else if (Parse(line)?["message"]?["content"] is JsonArray parts)
        {
            text = string.Join('\n', parts.Select(p => Field(p, "text")));
        }
        else
        {
            _ = Fail("transcript-line-unparsable");
        }
        return (text, transcript);
    }

    internal async Task<HookDecision> Done()
    {
        if (_event.StopHookActive)
        {
            return Allow;
        }

        var (text, transcript) = LastMessage();
        if (text.Length == 0)
        {
            return Allow;
        }

        var done = ClaimsDone(text);
        if (!done && Input["background_tasks"] is JsonArray { Count: > 0 })
        {
            return Allow;
        }

        return await CheckCompletion(text, transcript, done).ConfigureAwait(false);
    }

    private async Task<HookDecision> CheckCompletion(string text, string? transcript, bool done)
    {
        var budget = Budget("AW_DONE_GATE_BUDGET_MS", 10000);
        var start = _runtime.Clock.GetTimestamp();
        var brief = await Judge(["brief", "get", "task:" + Sid], ms: budget).ConfigureAwait(false);
        if (brief.TimedOut || brief.ExitCode == 75)
        {
            return Allow;
        }

        LogJudgeExit(brief, "brief");
        if (done)
        {
            return CheckEvidence(text, brief.Stdout);
        }

        var data = new JsonObject { ["transcriptTail"] = text };
        var row = Parse(brief.Stdout);
        if (row != null)
        {
            data["brief"] = (row["brief"] ?? row).ToString();
        }

        Attach(data, transcript ?? text);
        budget -= (int)_runtime.Clock.GetElapsedTime(start).TotalMilliseconds;
        if (budget <= 0)
        {
            return Fail("timeout");
        }

        var ask = await Judge(["ask-check"], data, budget).ConfigureAwait(false);
        LogJudgeExit(ask, "ask-check");
        if (ask.ExitCode != 2 || Sid.Length == 0)
        {
            return Allow;
        }

        return ContinueTurn();
    }

    private void LogJudgeExit(ProcessRunResult result, string verb)
    {
        if (result.ExitCode is 0 or 75 || result.TimedOut || (verb == "ask-check" && result.ExitCode == 2)
            || result.Stderr.StartsWith("no brief for", StringComparison.Ordinal))
        {
            return;
        }

        _ = Fail(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"judge-{verb}-exit-{result.ExitCode}"));
    }

    private HookDecision ContinueTurn()
    {
        var file = Sessions + "/" + Sid + ".json";
        using var lease = Files.Acquire(file + ".lock", 250);
        if (lease == null || !Files.Save(file, new JsonObject { ["auto_continued_at"] = Timestamp }.ToJsonString()))
        {
            return Fail("write-failed");
        }

        return Block("Next step already authorized by the brief or plan — continuing without asking.");
    }

    private static bool ClaimsDone(string text)
    {
        var fenced = false;
        foreach (var line in text.Split('\n'))
        {
            var s = line.TrimStart(' ', '*', '_', '#');
            if (s.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; continue; }
            if (fenced || s.StartsWith('|') || s.TrimEnd().EndsWith('?'))
            {
                continue;
            }

            if (!Matches(s, @"(?i)\b(not|never|isn't|wasn't|haven't|aren't)\b")
                && Matches(s, @"(?i)(^|\b(is|are|was|were|all|everything|now|it's|we|i|i've|i'm|been) )"
                + @"(done|complete|completed|finished|merged|shipped|ready for review)\b"))
            {
                return true;
            }
        }
        return false;
    }

    private HookDecision CheckEvidence(string text, string brief)
    {
        var file = Sessions + "/" + Sid + ".sort.json";
        var state = Parse(Files.Read(file));
        if (state?["requirements"] is JsonObject rules && Field(rules, "uiEvidence") == "true")
        {
            if (!Matches(text, @"(?i)screenshot|ui-evidence|playwright|verify-web|verify-ios|snapshot_ui|\.png\b"))
            {
                return Block("This session changes the UI (judged from your prompt). Show UI evidence ("
                    + "a screenshot, a Playwright/ui-evidence run or an iOS snapshot) before claiming done.");
            }

            _ = rules.Remove("uiEvidence");
            _ = Files.Save(file, state.ToJsonString());
        }
        return brief.Length > 0
            || Matches(text, @"(?i)https?://|npm (run|test)|pytest|vitest|PR #[0-9]+|dotnet (test|build|run)|"
            + @"cargo (test|build|nextest)|go (test|build|vet)|xunit|[0-9]+ passed|passed!")
            ? Allow : Block("Claiming done with no evidence mentioned (no command output, no PR link, no test run). Show the proof.");
    }

}
