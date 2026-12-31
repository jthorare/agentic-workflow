namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One finding to post as a comment on its line.</summary>
/// <param name="Head">The commit the finding was made for.</param>
/// <param name="Path">The file.</param>
/// <param name="Line">The line in the new file.</param>
/// <param name="Text">The comment as the person left it.</param>
/// <param name="Finding">The finding's own words.</param>
public sealed record ReviewFindingSend(string Head, string Path, int Line, string Text, string Finding);
