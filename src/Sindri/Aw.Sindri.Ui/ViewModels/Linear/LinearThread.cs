using Aw.Sindri.Contracts.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>One thread of an issue's comments: a first comment and the replies to it.</summary>
/// <param name="RootId">The Linear id of the thread's first comment: what a reply in the thread is sent with as its parent.</param>
/// <param name="Head">The first comment; null when it is older than the comments that were read (only its replies are known).</param>
/// <param name="Replies">The replies, oldest first.</param>
internal sealed record LinearThread(string RootId, LinearComment? Head, IReadOnlyList<LinearComment> Replies);
