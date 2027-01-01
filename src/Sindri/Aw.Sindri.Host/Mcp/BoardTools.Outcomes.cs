using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

internal static partial class BoardTools
{
    /// <summary>The outcomes tool.</summary>
    internal const string Outcomes = "board_outcomes";

    // why no stored value: 'All' in the other file reads it while the class starts, and the order of two files is not fixed
    private static Tool OutcomesTool => new()
    {
        Name = Outcomes,
        Description = "Read what every card of one Sindri board proved, finished cards included: proven, unproven, stale "
            + "or waiting for a person's look, with the first before and after value. Read-only: "
            + "no tool makes or hands in a proof. Titles and values are fenced as untrusted.",
        InputSchema = ContextTools.Schema(ContextTools.PageProperties(("board", BoardIdProp)), required: ["board"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };
}
