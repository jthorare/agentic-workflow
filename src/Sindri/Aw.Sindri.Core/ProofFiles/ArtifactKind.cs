namespace Aw.Sindri.Core.ProofFiles;

/// <summary>The kinds of visual proof "sindri artifact attach" takes.</summary>
public enum ArtifactKind
{
    /// <summary>A PNG image, passed through after a magic-byte check.</summary>
    Png = 1,

    /// <summary>An SVG drawing, rebuilt from an allowlist.</summary>
    Svg = 2,

    /// <summary>An HTML page, rebuilt from an allowlist.</summary>
    Html = 3,
}
