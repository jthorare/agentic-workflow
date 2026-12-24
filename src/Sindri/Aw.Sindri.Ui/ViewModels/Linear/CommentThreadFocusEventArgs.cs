namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>A comment thread asked for focus.</summary>
/// <param name="thread">The thread.</param>
/// <param name="where">Its reply box or its Reply button.</param>
internal sealed class CommentThreadFocusEventArgs(CommentThreadViewModel thread, CommentThreadFocus where) : EventArgs
{
    /// <summary>Gets the thread.</summary>
    internal CommentThreadViewModel Thread { get; } = thread;

    /// <summary>Gets where in the thread focus goes.</summary>
    internal CommentThreadFocus Where { get; } = where;
}
