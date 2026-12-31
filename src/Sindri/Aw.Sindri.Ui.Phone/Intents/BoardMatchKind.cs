namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>Outcome of resolving a spoken board name against <see cref="BoardCache"/>.</summary>
internal enum BoardMatchKind
{
    /// <summary>No board matched the query.</summary>
    NotFound = 0,

    /// <summary>Exactly one board matched by id, exact name, or unique prefix.</summary>
    Matched = 1,

    /// <summary>Multiple boards matched the prefix and the caller must disambiguate.</summary>
    Ambiguous = 2,
}
