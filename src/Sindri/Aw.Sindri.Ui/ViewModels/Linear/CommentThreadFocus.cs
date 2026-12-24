namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>Where a comment thread asks focus to go.</summary>
internal enum CommentThreadFocus
{
    /// <summary>The thread's reply box, just opened.</summary>
    ReplyBox,

    /// <summary>The thread's Reply button, after its box closed (posted or cancelled).</summary>
    ReplyButton,
}
