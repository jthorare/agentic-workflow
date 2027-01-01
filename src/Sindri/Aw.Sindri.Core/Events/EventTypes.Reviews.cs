namespace Aw.Sindri.Core.Events;

/// <summary>The Reviews list's event types (#5996), split out of EventTypes for its file-length limit.</summary>
public static partial class EventTypes
{
    /// <summary>Serve read PRs from the forge and what the Reviews list shows of their CI or required checks changed.</summary>
    public const string ReviewCiChanged = "review.ci.changed";

    /// <summary>A person submitted a pull request review verdict through POST /sindri/reviews/{owner}/{repo}/{number}/submit.</summary>
    public const string ReviewSubmitted = "review.submitted";
}
