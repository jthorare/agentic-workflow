namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Where focus goes in the Linear issue sheet when the view model asks.</summary>
internal enum LinearIssueFocus
{
    /// <summary>The title box, after an applied save: only when focus is still in the form, or nowhere.</summary>
    Title,

    /// <summary>The title box, after Keep editing: the owner asked to go back to the form.</summary>
    Form,

    /// <summary>The conflict banner (after a 409).</summary>
    Banner,

    /// <summary>The Keep editing button of the discard question.</summary>
    KeepEditing,

    /// <summary>The comment box, after a comment is posted: only when focus is still in it or its buttons, or nowhere.</summary>
    CommentBox,

    /// <summary>The Retry button after a retried read failed again: only when focus is still in the problem or note bar, or nowhere.</summary>
    ReadRetry,

    /// <summary>The loaded sheet's first focusable control after a retried read succeeded: only when focus is still in the problem or note bar, or nowhere.</summary>
    Sheet,
}
