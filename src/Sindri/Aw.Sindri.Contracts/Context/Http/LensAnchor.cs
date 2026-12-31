using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The node a lenses view is about.</summary>
/// <param name="Key">Its key.</param>
/// <param name="Label">Its label as the caller reads it (cleaned; fenced for a session).</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Trust">Whether its label may be read as instructions.</param>
public sealed record LensAnchor(NodeKey Key, string Label, NodeKind Kind, Results.Trust Trust)
{
    /// <inheritdoc />
    public override string ToString() => "LensAnchor(hidden)";
}
