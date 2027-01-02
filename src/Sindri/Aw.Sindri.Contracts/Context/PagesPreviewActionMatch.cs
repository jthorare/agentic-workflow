namespace Aw.Sindri.Contracts.Context;

/// <summary>The action of the matched page a line names.</summary>
/// <param name="Key">The action's key.</param>
/// <param name="Name">Its name on the map.</param>
public sealed record PagesPreviewActionMatch(string Key, string Name)
{
    /// <inheritdoc />
    public override string ToString() => "PagesPreviewActionMatch(hidden)";
}
