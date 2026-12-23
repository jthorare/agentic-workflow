namespace Aw.Sindri.Core.Events;

/// <summary>The Reviews list's event types (#5996), split out of EventTypes for its file-length limit.</summary>
public static partial class EventTypes
{
    /// <summary>Serve read PRs from the forge and what the Reviews list shows of their CI or required checks changed.</summary>
    public const string ReviewCiChanged = "review.ci.changed";
}
