using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{
    private static JsonNode? Usage(JsonObject? row) => row?["message"]?["usage"] ?? row?["payload"]?["info"]?["last_token_usage"];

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

        var usage = text.Split('\n').Reverse().Select(Parse).Select(Usage).FirstOrDefault(u => u != null);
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
