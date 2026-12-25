namespace Aw.Sindri.Ui.Platform;

/// <summary>One unsent comment on one line (<see cref="ReviewDraftPrefs"/>).</summary>
/// <param name="Path">The file.</param>
/// <param name="Line">The line in the head's version.</param>
/// <param name="Code">The line's text when the comment was written: how it finds its line again.</param>
/// <param name="Body">The person's text.</param>
/// <param name="Around">The text of the lines above and below it in its hunk: which of several equal lines it is.</param>
/// <param name="Head">The head commit <paramref name="Line"/> was read at.</param>
internal sealed record ReviewDraftCommentPrefs(string Path, int Line, string Code, string Body, string? Around = null, string? Head = null);
