using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>What 'board_settle' did to a card's worktrees.</summary>
/// <param name="Removed">The trees it removed: a tracked one by its id, one a workflow run made by its folder.</param>
/// <param name="Kept">The trees it left as they are.</param>
internal sealed record SettledWorktrees(IReadOnlyList<string> Removed, IReadOnlyList<KeptWorktree> Kept)
{
    /// <summary>Puts the removed trees on an error that came after their removal: a second try finds them gone, so the step takes their names from here.</summary>
    /// <param name="error">Why the settle stopped.</param>
    /// <returns>The error with <see cref="BoardSettled.RemovedField"/>, or as it was when nothing was removed.</returns>
    internal Error On(Error error)
    {
        if (Removed.Count == 0)
        {
            return error;
        }

        using var names = JsonDocument.Parse(new JsonArray([.. Removed.Select(static name => (JsonNode?)JsonValue.Create(name))]).ToJsonString());
        return error.WithExtension(BoardSettled.RemovedField, names.RootElement.Clone());
    }
}
