using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class SindriTools
{
    /// <summary>sindri_handoff's name.</summary>
    internal const string Handoff = "sindri_handoff";

    /// <summary>sindri_handoff's definition.</summary>
    internal static Tool HandoffTool { get; } = new()
    {
        Name = Handoff,
        Description = "Hand work to Sindri on this machine: makes a work item and keeps the whole prompt, branch, links and labels in it. "
            + "Every handoff carries a 5-line brief (goal, currentState, openFiles, nextAction, blockers; one line each) so the next session can pick the work up cold. "
            + "The prompt may be 65,536 characters; the item body starts with the brief and keeps its first 4,000 characters. Same as 'sindri handoff send'.",
        InputSchema = ContextTools.Schema(new JsonObject
        {
            ["title"] = ContextTools.Property("string", "The item's title (1 to 200 characters)", bounds: new ContextTools.PropertyBounds(MinLength: 1, MaxLength: 200)),
            ["source"] = ContextTools.Property("string", "Who sends it: 1 to 32 characters of a-z, 0-9, '.', '_' and '-' (default mcp)"),
            ["repo"] = ContextTools.Property("string", "A repo of the profile; left out, the repo of this registration"),
            ["branch"] = ContextTools.Property("string", "The branch it names"),
            ["prompt"] = ContextTools.Property("string", "The full prompt", bounds: new ContextTools.PropertyBounds(MaxLength: 65_536)),
            ["offerKey"] = ContextTools.Property("string", "Your id for this offer; left out, the item id stands in"),
            ["links"] = new JsonObject
            {
                ["type"] = "array",
                ["description"] = "Links, at most 50, each {label, url} with an http or https url",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject { ["label"] = new JsonObject { ["type"] = "string" }, ["url"] = new JsonObject { ["type"] = "string" } },
                    ["required"] = new JsonArray("label", "url"),
                },
            },
            ["labels"] = new JsonObject { ["type"] = "array", ["description"] = "Labels, at most 20", ["items"] = new JsonObject { ["type"] = "string" } },
            ["brief"] = new JsonObject
            {
                ["type"] = "object",
                ["description"] = "The 5-line cold-switch brief: each value is one line of 1 to 300 characters; write 'none' when there is nothing",
                ["properties"] = new JsonObject
                {
                    ["goal"] = new JsonObject { ["type"] = "string", ["description"] = "What the work is for" },
                    ["currentState"] = new JsonObject { ["type"] = "string", ["description"] = "Where it stands now" },
                    ["openFiles"] = new JsonObject { ["type"] = "string", ["description"] = "The files to open first" },
                    ["nextAction"] = new JsonObject { ["type"] = "string", ["description"] = "The one thing to do next" },
                    ["blockers"] = new JsonObject { ["type"] = "string", ["description"] = "What stops it, or none" },
                },
                ["required"] = new JsonArray("goal", "currentState", "openFiles", "nextAction", "blockers"),
            },
        }, required: ["title", "brief"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = false },
    };
}
