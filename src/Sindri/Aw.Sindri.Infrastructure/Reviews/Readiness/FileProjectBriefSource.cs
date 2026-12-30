using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// Reads the frozen project brief for one pull request from
/// <c language="text">$AW_SINDRI_HOME/reviews/briefs/&lt;repoId&gt;/&lt;number&gt;.json</c>. A missing, unreadable or invalid file
/// returns <see cref="SindriErrors.ReadyProofUnavailable"/> (SND-READY-002), so readiness holds.
/// </summary>
internal sealed class FileProjectBriefSource(ISindriHome home) : IProjectBriefSource
{
    private readonly string _root = Path.Combine(home.Path, "reviews", "briefs");

    public async ValueTask<Result<ProjectBrief>> Read(ProjectProofRequest request, CancellationToken cancellationToken)
    {
        var parsed = await ReadinessJsonFile.Read<ProjectBrief>(_root, request, "no frozen brief for this pull request", cancellationToken).ConfigureAwait(false);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        return Problem(parsed.Value) is { } issue
            ? SindriErrors.ReadyProofUnavailable.With(issue)
            : parsed.Value;
    }

    private static string? Problem(ProjectBrief brief) =>
        string.IsNullOrWhiteSpace(brief.ScopeDigest) || string.IsNullOrWhiteSpace(brief.AmendmentDigest) || string.IsNullOrWhiteSpace(brief.ApprovedSourceDigest)
            ? "the frozen brief is missing a required digest"
            : brief.Requirements.Count == 0 || brief.Requirements.Any(static r => r is null || string.IsNullOrWhiteSpace(r.Requirement) || string.IsNullOrWhiteSpace(r.Owner))
                ? "the frozen brief must list at least one valid requirement"
                : null;
}
