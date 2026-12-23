namespace Aw.Sindri.Host.Endpoints;

/// <summary>The reads that answer with text written outside Sindri.</summary>
internal enum OutsideText
{
    NeedsYou,
    Items,
    Item,
    Timeline,
    Queue,
    WorkflowRuns,
    WorkflowRun,
}

/// <summary>
/// Writes a read's answer with its outside text inside the untrusted fence, for a session caller and for any caller that sends fence=1 (#5797). A port because the fence lives in the MCP
/// namespace, which already depends on this one (ARCH-CYCLE-001).
/// </summary>
internal interface IOutsideTextFencing
{
    /// <summary>The answer as a fenced caller reads it.</summary>
    /// <param name="value">The answer.</param>
    /// <param name="kind">Which read it is.</param>
    /// <returns>The JSON answer with the text fenced.</returns>
    public IResult Fenced<T>(T value, OutsideText kind);
}
