namespace Aw.Sindri.Ui.Platform;

/// <summary>The remote hosts the app knows, and the ssh config aliases that are not added yet.</summary>
public sealed class RemoteHostList
{
    /// <summary>A list.</summary>
    /// <param name="hosts">The added hosts.</param>
    /// <param name="suggestions">Aliases of the person's ssh config that are not in <paramref name="hosts"/>.</param>
    public RemoteHostList(IReadOnlyList<RemoteHostRow> hosts, IReadOnlyList<string> suggestions)
    {
        (Hosts, Suggestions) = (hosts, suggestions);
    }

    /// <summary>Gets the added hosts.</summary>
    public IReadOnlyList<RemoteHostRow> Hosts { get; }

    /// <summary>Gets the ssh config aliases not added yet.</summary>
    public IReadOnlyList<string> Suggestions { get; }
}
