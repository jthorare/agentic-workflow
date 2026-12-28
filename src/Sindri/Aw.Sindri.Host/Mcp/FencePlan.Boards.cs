namespace Aw.Sindri.Host.Mcp;

/// <summary>The fence plans of the boards' newer reads.</summary>
internal sealed partial record FencePlan
{
    /// <summary>GET /sindri/boards/{board}/numbers for a fenced caller: the board's name, the rescued cards' titles and the repeated steps' workflow and node names.</summary>
    internal static FencePlan BoardNumbers { get; } = new("sindri:board", [new("board"), new("numbers.rescues.named[].title"), new("numbers.repeats.named[].workflow"), new("numbers.repeats.named[].step")]);

    /// <summary>POST /sindri/boards/{board}/bindings, state update and board_binding_* MCP writes for a fenced caller: action name, filter strings and input templates.</summary>
    internal static FencePlan BoardBinding { get; } = new("sindri:board",
    [
        new("binding.actionName"), new("binding.filter.issueKeyPrefix"), new("binding.filter.sourceKind"),
        new("binding.filter.titleContains"), new("binding.inputMap", EveryString: true),
    ]);

    /// <summary>A card agent's question to the home Mate and its answer (issue 6109): both texts are untrusted data.</summary>
    internal static FencePlan MateAsk { get; } = new("sindri:mate-ask", [new("question", AuthorField: "askedBy"), new("answer", AuthorField: "answeredBy")]);

    /// <summary>GET /sindri/search for a session (issue 6088): each title and each state name; keys, numbers and repos are not free text.</summary>
    internal static FencePlan Search { get; } = new("sindri:search", [new("pullRequests[].title"), new("issues[].title"), new("issues[].state", Mark: false)]);
}
