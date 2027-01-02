namespace Aw.Sindri.Contracts.Routes;

/// <summary>The MCP tools that can hold a call open. 'sindri gateway stdio' shortens their wait, so that its own deadline never cuts one off.</summary>
public static class McpToolNames
{
    /// <summary>Runs a workflow and waits for its answer.</summary>
    public const string WorkflowCall = "workflow_call";

    /// <summary>Waits for a workflow run.</summary>
    public const string WorkflowWait = "workflow_wait";

    /// <summary>Waits for a pull request.</summary>
    public const string PrWait = "pr_wait";

    /// <summary>Asks the Mate and waits for its answer.</summary>
    public const string MateAsk = "mate_ask";

    /// <summary>The longest <see cref="WorkflowCall"/> waits, in seconds.</summary>
    public const int WorkflowCallMaxWaitSeconds = 240;
}
