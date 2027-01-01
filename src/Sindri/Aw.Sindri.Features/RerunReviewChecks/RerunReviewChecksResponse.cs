using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.RerunReviewChecks;

/// <summary>What a press did.</summary>
/// <param name="Rerun">The failed checks GitHub took; 0 when it has none it can run again.</param>
/// <param name="Unsure">True when the forge did not answer, so the checks may or may not be running.</param>
internal sealed record RerunReviewChecksResponse(int Rerun, bool Unsure = false)
{
    /// <summary>The failed checks GitHub did not take, when it took others.</summary>
    public IReadOnlyList<PullRefusedCheck> Refused { get; init; } = [];
}
