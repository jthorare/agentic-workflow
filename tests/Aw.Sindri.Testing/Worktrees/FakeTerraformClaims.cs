using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Testing.Worktrees;

/// <summary>An <see cref="ITerraformClaims"/> in memory: it answers the claim a test set for every folder, or none.</summary>
public sealed class FakeTerraformClaims : ITerraformClaims
{
    /// <summary>The claim every lookup answers; null means no claim.</summary>
    public TerraformClaim? Claim { get; set; }

    /// <summary>The folders the launch check asked about, in order.</summary>
    public IReadOnlyList<string> Asked => _asked;

    private readonly List<string> _asked = [];

    /// <inheritdoc/>
    public ValueTask<TerraformClaim?> Conflict(string worktreePath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _asked.Add(worktreePath);
        return ValueTask.FromResult(Claim);
    }
}
