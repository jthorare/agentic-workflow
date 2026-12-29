namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One comment of a review thread. The author and the body are the forge's text, shown as plain text.</summary>
internal sealed record ReviewThreadCommentViewModel(string Author, string Body, string When);
