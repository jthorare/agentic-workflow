using Aw.Evidence.Core.Guard;

namespace Aw.Evidence.Core.Publishing;

/// <summary>Where evidence may go. Runs use seeded or scrubbed local/preview data (no PII gate).</summary>
/// <remarks>The host guard keeps prod out; screenshots and overlays upload directly without a provenance block or approval prompt.</remarks>
public static class PublishPolicy
{
    /// <summary>Linear takes evidence from any run (seeded or scrubbed local/preview data).</summary>
    /// <param name="provenance">The data's provenance (informational).</param>
    /// <returns>Always true.</returns>
    public static bool CanUploadToLinear(Provenance provenance)
    {
        _ = provenance;
        return true;
    }

    /// <summary>GitHub comments carry image URLs whenever an approved uploader is configured.</summary>
    /// <param name="provenance">The data's provenance (informational).</param>
    /// <param name="hasApprovedUploader">Whether an approved uploader is configured.</param>
    /// <returns>Whether images may be linked from a PR.</returns>
    public static bool CanEmbedImagesInPr(Provenance provenance, bool hasApprovedUploader)
    {
        _ = provenance;
        return hasApprovedUploader;
    }
}
