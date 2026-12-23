namespace Aw.Sindri.Core.Events;

/// <summary>The inbox triage event types (Boards PR 7), split out of EventTypes for its file-length limit.</summary>
public static partial class EventTypes
{
    /// <summary>The owner put a held question back for triage.</summary>
    public const string TriageReopened = "triage.reopened";
}
