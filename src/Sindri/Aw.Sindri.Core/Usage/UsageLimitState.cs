namespace Aw.Sindri.Core.Usage;

/// <summary>Whether what is left of a provider is known.</summary>
public enum UsageLimitState
{
    /// <summary>A figure was read.</summary>
    Ok = 1,

    /// <summary>The provider has written no figure on this computer.</summary>
    Missing,

    /// <summary>What it wrote can't be read.</summary>
    Unreadable,
}
