using Aw.Sindri.Core.Forge;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Forge;

/// <summary><see cref="IBranchTips"/> through git in the checkout: 'rev-parse --verify' for a tip and 'merge-base --is-ancestor' for the history. Every value goes after '--end-of-options' or is checked first, so none reads as an option.</summary>
/// <param name="runner">Runs git.</param>
internal sealed class GitBranchTips(IToolRunner runner) : IBranchTips
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    public ValueTask<string?> Tip(string checkout, string branch, CancellationToken cancellationToken) => Commit(checkout, "refs/heads/", branch, cancellationToken);

    public ValueTask<string?> Pushed(string checkout, string branch, CancellationToken cancellationToken) => Commit(checkout, "refs/remotes/origin/", branch, cancellationToken);

    private ValueTask<string?> Commit(string checkout, string under, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        ArgumentNullException.ThrowIfNull(branch);
        var run = runner.Run("git", ["-C", checkout, "rev-parse", "--verify", "--quiet", "--end-of-options", $"{under}{branch}^{{commit}}"], _timeout, options: null, cancellationToken);
        var sha = run.Outcome == ToolOutcome.Exited && run.ExitCode == 0 ? run.Output.Trim() : string.Empty;
        return ValueTask.FromResult(IsSha(sha) ? sha : null);
    }

    public ValueTask<string?> Current(string checkout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        var run = runner.Run("git", ["-C", checkout, "symbolic-ref", "--quiet", "--short", "HEAD"], _timeout, options: null, cancellationToken);
        var branch = run.Outcome == ToolOutcome.Exited && run.ExitCode == 0 ? run.Output.Trim() : string.Empty;
        return ValueTask.FromResult(branch.Length > 0 ? branch : null);
    }

    public ValueTask<bool> Contains(string checkout, string tip, string ancestor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        if (!IsSha(tip) || !IsSha(ancestor))
        {
            return ValueTask.FromResult(false);
        }

        var run = runner.Run("git", ["-C", checkout, "merge-base", "--is-ancestor", ancestor, tip], _timeout, options: null, cancellationToken);
        return ValueTask.FromResult(run.Outcome == ToolOutcome.Exited && run.ExitCode == 0);
    }

    public ValueTask<bool> OnRemoteBranch(string checkout, string sha, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        ArgumentNullException.ThrowIfNull(branch);
        if (!IsSha(sha) || branch.Length == 0)
        {
            return ValueTask.FromResult(false);
        }

        // why the full ref name: a branch name from the forge is data, and behind 'refs/remotes/origin/' git can't read it as an option
        var run = runner.Run("git", ["-C", checkout, "merge-base", "--is-ancestor", sha, "refs/remotes/origin/" + branch], _timeout, options: null, cancellationToken);
        return ValueTask.FromResult(run.Outcome == ToolOutcome.Exited && run.ExitCode == 0);
    }

    private static bool IsSha(string? value) => value is { Length: 40 or 64 } && value.All(char.IsAsciiHexDigit);
}
