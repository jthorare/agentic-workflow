namespace Aw.Sindri.Core.PublicText;

/// <summary>What a line of public text belongs to, which decides the rules it gets.</summary>
public enum PublicTextKind
{
    /// <summary>Code, commit messages, branch names, titles and comments.</summary>
    Other,

    /// <summary>A documentation page.</summary>
    Docs,

    /// <summary>A shared board's folder.</summary>
    Board,
}
