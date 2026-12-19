namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>What a TypeScript or JavaScript token is, as far as the scanner tells (no keyword table: a keyword is an <see cref="Word"/>).</summary>
internal enum TsTokenKind
{
    /// <summary>An identifier or keyword.</summary>
    Word,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A quoted string.</summary>
    String,

    /// <summary>A template literal, whole, nested expressions included.</summary>
    Template,

    /// <summary>A regular-expression literal.</summary>
    Regex,

    /// <summary>An operator or bracket.</summary>
    Punct,
}
