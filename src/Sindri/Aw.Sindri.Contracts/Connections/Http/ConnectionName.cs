namespace Aw.Sindri.Contracts.Connections.Http;

/// <summary>
/// A connection's name: '&lt;service&gt;:&lt;label&gt;' ('linear:work'), both parts lowercase letters, digits and '-' (1 to 32 characters, starting with a letter or digit).
/// </summary>
public readonly record struct ConnectionName
{
    /// <summary>Gets the service part ('linear').</summary>
    public string Service { get; init; }
    /// <summary>Gets the label part ('work').</summary>
    public string Label { get; init; }
}
