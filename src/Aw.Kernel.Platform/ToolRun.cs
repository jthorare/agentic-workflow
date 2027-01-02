namespace Aw.Kernel.Platform;

/// <summary>The end of a tool run.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="ExitCode">The exit code when it exited, otherwise -1.</param>
/// <param name="Output">Its standard output when it exited, otherwise empty. May hold a secret: never log it.</param>
/// <param name="Error">Its standard error when it exited, otherwise empty. For a caller that classifies a failure by it. Never log it; show a person at most one line of it, redacted and cut.</param>
public sealed record ToolRun(ToolOutcome Outcome, int ExitCode, string Output, string Error = "")
{
    /// <summary>The tool wasn't on PATH.</summary>
    public static ToolRun Missing { get; } = new(ToolOutcome.Missing, -1, "");

    /// <summary>The tool ran past its timeout.</summary>
    public static ToolRun TimedOut { get; } = new(ToolOutcome.TimedOut, -1, "");

    /// <summary>The caller cancelled the run.</summary>
    public static ToolRun Cancelled { get; } = new(ToolOutcome.Cancelled, -1, "");
}
