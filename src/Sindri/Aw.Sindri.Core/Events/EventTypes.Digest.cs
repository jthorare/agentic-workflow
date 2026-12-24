namespace Aw.Sindri.Core.Events;

/// <summary>The daily digest's event types (issue 5255), split out of EventTypes for its file-length limit.</summary>
public static partial class EventTypes
{
    /// <summary>A digest was delivered for one due time.</summary>
    public const string DigestDelivered = "digest.delivered";

    /// <summary>A due time had nothing to say, or the digest was turned on: nothing was delivered, and the next digest starts here.</summary>
    public const string DigestMarked = "digest.marked";
}
