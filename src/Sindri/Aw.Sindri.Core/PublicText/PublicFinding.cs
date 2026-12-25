namespace Aw.Sindri.Core.PublicText;

/// <summary>A line that breaks a rule. It never holds the text that was found.</summary>
/// <param name="Source">Where the line stands.</param>
/// <param name="Line">The line number.</param>
/// <param name="Rule">The rule's number (1 to 6).</param>
/// <param name="What">The kind of thing, such as 'link' or 'private name'.</param>
public sealed record PublicFinding(string Source, int Line, int Rule, string What);
