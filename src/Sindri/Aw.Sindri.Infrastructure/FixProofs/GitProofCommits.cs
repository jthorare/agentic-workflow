using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary><see cref="IProofCommits"/> through git in the checkout. It never fetches, and every value goes after '--end-of-options' or is a full commit id.</summary>
/// <param name="runner">Runs git.</param>
internal sealed class GitProofCommits(IToolRunner runner) : IProofCommits
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    public ValueTask<string?> Find(string checkout, string commit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        ArgumentNullException.ThrowIfNull(commit);

        // why only hex or HEAD: a branch or an expression can name another commit a moment later
        return ValueTask.FromResult(string.Equals(commit, "HEAD", StringComparison.Ordinal) || (commit.Length is >= 7 and <= 64 && commit.All(char.IsAsciiHexDigit))
            ? Sha(Git(checkout, cancellationToken, "rev-parse", "--verify", "--quiet", "--end-of-options", commit + "^{commit}"))
            : null);
    }

    public ValueTask<string?> Start(string checkout, string commit, string other, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        return ValueTask.FromResult(IsSha(commit) && IsSha(other) ? Sha(Git(checkout, cancellationToken, "merge-base", commit, other)) : null);
    }

    public ValueTask<bool> Follows(string checkout, string newer, string older, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        return ValueTask.FromResult(IsSha(newer) && IsSha(older) && Git(checkout, cancellationToken, "merge-base", "--is-ancestor", older, newer) is not null);
    }

    private static string? Sha(string? output) => output?.Trim() is { } sha && IsSha(sha) ? sha : null;

    private static bool IsSha(string? value) => value is { Length: 40 or 64 } && value.All(char.IsAsciiHexDigit);

    // what git printed, or null when it did not end with 0
    private string? Git(string checkout, CancellationToken cancellationToken, params string[] arguments)
    {
        var run = runner.Run("git", ["--no-replace-objects", "-C", checkout, .. arguments], _timeout, options: null, cancellationToken);
        return run is { Outcome: ToolOutcome.Exited, ExitCode: 0 } ? run.Output : null;
    }
}
