using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What <see cref="IBoardWritePort.CreateBoard"/> created.</summary>
/// <param name="BoardId">The created board's id.</param>
/// <param name="Name">The stored board name.</param>
/// <param name="Repo">The resolved 'owner/name' repo filter, or null.</param>
/// <param name="ProjectKey">The resolved Linear project key ('linear:project/&lt;id&gt;'), or null.</param>
public sealed record BoardMade(BoardId BoardId, string Name, string? Repo, string? ProjectKey = null);
