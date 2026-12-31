namespace Aw.Sindri.Contracts.Connections.Http;

/// <summary>
/// A connection's name: '&lt;service&gt;:&lt;label&gt;' ('linear:work'), both parts lowercase letters, digits and '-' (1 to 32 characters, starting with a letter or digit).
/// </summary>
public readonly partial record struct ConnectionName
{
    public string Service { get; init; }
    public string Label { get; init; }
}
