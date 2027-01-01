namespace Aw.Sindri.Core.Workshop;

/// <summary>A settings file as it was read together with the steps. A person approves it with them, and a run uses exactly these values.</summary>
/// <param name="path">Its path as the workshop file writes it.</param>
/// <param name="hash">The SHA-256 of its bytes, or null when it isn't there.</param>
/// <param name="values">Its variables.</param>
public sealed class WorkshopSettingsFile(string path, string? hash, IReadOnlyDictionary<string, string> values)
{
    /// <summary>Gets its path as the workshop file writes it.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the names it sets, which may be shown.</summary>
    public IReadOnlyList<string> Names { get; } = [.. values.Keys.Order(StringComparer.Ordinal)];

    /// <summary>Gets whether the file was there.</summary>
    public bool Found => Hash is not null;

    /// <summary>Gets the SHA-256 of its bytes. It stays inside the hash of the plan.</summary>
    internal string? Hash { get; } = hash;

    /// <summary>Gets its variables. Their values are never shown.</summary>
    public IReadOnlyDictionary<string, string> Values { get; } = values;

    /// <summary>A file that isn't there.</summary>
    /// <param name="path">Its path.</param>
    /// <returns>The file.</returns>
    public static WorkshopSettingsFile Missing(string path) => new(path, hash: null, new Dictionary<string, string>(StringComparer.Ordinal));
}
