namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>A comment on one line of the head's version of a file (<see cref="ReviewSend"/>).</summary>
/// <param name="Path">The file.</param>
/// <param name="Line">The line in the head's version.</param>
/// <param name="Body">The person's text.</param>
internal sealed record ReviewCommentSend(string Path, int Line, string Body);
