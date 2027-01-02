using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>One map version (table map_version).</summary>
/// <param name="Number">Its number (shown as "map v13"), assigned by the store in order.</param>
/// <param name="Repo">The repo it maps.</param>
/// <param name="Commit">The commit it was built at, or null for an imported map that names none.</param>
/// <param name="KeyVersion">The EntryKey version of its keys.</param>
/// <param name="Created">When it was written.</param>
/// <param name="Status">Its lifecycle state.</param>
public sealed record MapVersion(int Number, ContextRepoName Repo, string? Commit, int KeyVersion, DateTimeOffset Created, MapVersionStatus Status)
{
    /// <summary>The hash of the map rules it was built under, or null when none was recorded (a version built before issue 1041, or imported).</summary>
    public string? Ruleset { get; init; }
    /// <summary>The ‘pinHashes’ field of MapVersion.</summary>
    public IReadOnlyDictionary<string, string>? PinHashes { get; init; }
    /// <summary>The ‘checks’ field of MapVersion.</summary>
    public string? Checks { get; init; }
    /// <summary>The ‘dropped’ field of MapVersion.</summary>
    public IReadOnlyList<RoleDropped>? Dropped { get; init; }

    /// <inheritdoc />
    public override string ToString() => "MapVersion(hidden)";
}
