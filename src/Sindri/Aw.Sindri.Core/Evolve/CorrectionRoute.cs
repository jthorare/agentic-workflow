namespace Aw.Sindri.Core.Evolve;

/// <summary>Where a grouped correction goes.</summary>
internal enum CorrectionRoute
{
    /// <summary>Not enough independent support yet; nothing is saved.</summary>
    Wait,

    /// <summary>Two or more independent confirmed fixes and nothing against it: saved as a private proposal.</summary>
    Nominate,

    /// <summary>Support and contradicting evidence both exist: kept for private inspection, never nominated on its own.</summary>
    Inspect,
}
