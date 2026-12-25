namespace Aw.Sindri.Host.Mcp;

/// <summary>The fence plans of the boards' newer reads.</summary>
internal sealed partial record FencePlan
{
    /// <summary>GET /sindri/boards/{board}/numbers for a fenced caller: the board's name, the rescued cards' titles and the repeated steps' workflow and node names.</summary>
    internal static FencePlan BoardNumbers { get; } = new("sindri:board", [new("board"), new("numbers.rescues.named[].title"), new("numbers.repeats.named[].workflow"), new("numbers.repeats.named[].step")]);
}
