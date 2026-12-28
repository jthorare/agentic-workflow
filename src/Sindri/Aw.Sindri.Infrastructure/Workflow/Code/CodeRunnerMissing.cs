
namespace Aw.Sindri.Infrastructure.Workflow.Code;

/// <summary>The one sentence a Code step fails with when the program it starts is not there.</summary>
internal static class CodeRunnerMissing
{
    /// <summary>Names what is missing and the fix: the sandbox's own tool by its package, anything else by its path.</summary>
    /// <param name="runnerPath">The program the step could not start: the runner, or the 'bwrap' that wraps it.</param>
    /// <returns>The sentence.</returns>
    public static string Message(string runnerPath) =>
        string.Equals(Path.GetFileName(runnerPath), "bwrap", StringComparison.Ordinal)
            ? "bubblewrap is not installed, and a Code step needs it. Install it (`sudo apt install bubblewrap`), then run the step again."
            : $"Runner binary not found at {runnerPath}. Install it beside the Sindri host.";
}
