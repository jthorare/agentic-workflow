namespace Aw.Sindri.Core.Events;

/// <content>The writes Sindri sends to Linear for a caller.</content>
public static partial class EventTypes
{
    /// <summary>A caller created a Linear issue through Sindri.</summary>
    public const string LinearIssueCreated = "linear.issue.created";

    /// <summary>A caller posted a comment on a Linear issue through Sindri.</summary>
    public const string LinearCommentPosted = "linear.comment.posted";

    /// <summary>A caller changed fields of a Linear issue through Sindri.</summary>
    public const string LinearIssueChanged = "linear.issue.changed";

    /// <summary>The owner created a Linear project through Sindri.</summary>
    public const string LinearProjectCreated = "linear.project.created";

    /// <summary>The owner changed fields of a Linear project through Sindri.</summary>
    public const string LinearProjectChanged = "linear.project.changed";

    /// <summary>The owner posted a status update on a Linear project through Sindri.</summary>
    public const string LinearProjectUpdatePosted = "linear.project.update.posted";
}
