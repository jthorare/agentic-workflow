namespace Aw.RemoteLink.Core;

/// <summary>One line of a file with the bytes that ended it.</summary>
/// <param name="Content">The line without its line end.</param>
/// <param name="Terminator">The line end: <c>\n</c>, <c>\r\n</c> or empty for a last line with none.</param>
internal sealed record FileLine(string Content, string Terminator);
