using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{
    private static int ContextTokens(JsonObject? row)
    {
        if (Field(row, "type") == "assistant")
        {
            var usage = (row?["message"] as JsonObject)?["usage"];
            return Number(usage, "input_tokens") + Number(usage, "cache_read_input_tokens") + Number(usage, "cache_creation_input_tokens");
        }

        var info = (row?["payload"] as JsonObject)?["info"] as JsonObject;
        return Number(info?["last_token_usage"], "input_tokens");
    }

    internal async Task<HookDecision> Context()
    {
        if (Sid.Length == 0 || _event.TranscriptPath is not { Length: > 0 } path)
        {
            return Allow;
        }

        var dir = Env("AW_CONTEXT_GUARD_DIR", State + "/context-guard");
        var size = Env("AW_CONTEXT_GUARD_STATE_DIR", State + "/context-guard/state") + "/" + Sid + ".size";
        _ = long.TryParse(Files.Read(size), CultureInfo.InvariantCulture, out var last);
        var growth = Budget("AW_CONTEXT_GUARD_GROWTH_GATE_BYTES", 20000);
        if (Files.ReadTranscript(path, last + growth, usage: true) is not (var text, var bytes, _))
        {
            return Allow;
        }

        _ = Files.Save(size, bytes.ToString(CultureInfo.InvariantCulture));
        var limit = Number(Parse(Files.Read(dir + "/config.json")), "thresholdTokens");
        if (limit <= 0)
        {
            limit = 200000;
        }

        var tokens = ContextTokens(Parse(text));
        FeedContext(tokens >= limit);
        if (tokens < limit)
        {
            return Allow;
        }

        var row = new JsonObject { ["ts"] = Timestamp, ["agentId"] = Input["agent_id"]?.DeepClone(), ["sessionId"] = Sid, ["tokens"] = tokens };
        _ = Files.Append(dir + "/fires.jsonl", row.ToJsonString());
        return await ContextNotice(tokens, limit).ConfigureAwait(false);
    }

    // The problem aw-meta reads (docs/hooks/problem-feed.md). One per session, the lead's: a subagent's hook reads the lead's transcript. A check under the
    // limit drops it, and never makes the file. A lane writes none: 'aw-meta watch' already covers lanes.
    private void FeedContext(bool high)
    {
        const string Policy = "context-guard/1";
        const string Kind = "context-high";
        var file = State + "/problem-feed/context-guard/" + Sid + ".json";
        if (Env("AW_META_LANE").Length > 0 || (!high && !Files.Exists(file)))
        {
            return;
        }

        using var lease = Files.Acquire(file + ".lock", 2000);
        if (lease is null)
        {
            return;
        }

        var saved = Parse(Files.Read(file));
        var row = Number(saved, "version") == 1 && Field(saved, "policy") == Policy && saved is not null ? saved
            : new JsonObject { ["version"] = 1, ["policy"] = Policy, ["session"] = Sid, ["provider"] = ProviderKindNames.ToWireName(_event.Provider) };
        var problems = row["problems"] as JsonObject;
        var old = problems?[Kind];
        var now = new JsonObject();
        if (high)
        {
            now[Kind] = new JsonObject
            {
                ["key"] = $"{Sid}|{Kind}|main|{Policy}",
                ["kind"] = Kind,
                ["resource"] = "main",
                ["tool"] = "",
                ["failures"] = Number(old, "failures") + 1,
                ["denies"] = 0,
                ["advisories"] = Number(old, "advisories") + 1,
            };
        }

        row["problems"] = now;
        row["updatedAt"] = Timestamp;
        _ = Files.Save(file, row.ToJsonString());
    }

    private async Task<HookDecision> ContextNotice(long tokens, long limit)
    {
        var folder = Env("AW_DIGEST_DIR", State + "/digests");
        var message = string.Create(CultureInfo.InvariantCulture, $"This session's context is now ~{tokens} tokens (past the {limit}-token guard).");
        if (Field(Input, "agent_id").Length > 0)
        {
            return Note(message + " If your task can be handed off, consider writing a short handoff "
                + $"to {folder}/<task-slug>.md (goal, what's done, what's left, exact file paths) and returning your result now, "
                + "so the orchestrator can re-dispatch a fresh agent from that digest instead of continuing here.");
        }

        message += $" Consider writing a handoff digest to {folder}/<task-slug>.md for anything you'd want a fresh session to "
            + "pick up from, so future work here starts from the digest instead of re-reading everything.";
        var top = await Git("rev-parse", "--show-toplevel").ConfigureAwait(false);
        foreach (var path in TeamNotes(top))
        {
            message += $" The lead of the team writes its handoff note instead: {path}";
        }

        return Note(message);
    }

}
