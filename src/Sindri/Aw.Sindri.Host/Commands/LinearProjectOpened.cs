using System.Text.Json;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host.Commands;

/// <summary>The opened values of 'sindri linear project edit' (#5489): Linear's own, read live just before the send, so only a change somebody made in Linear between that read and the change route's own is a conflict.</summary>
internal static class LinearProjectOpened
{
    /// <summary>The change's body: Linear's value of every changed field as the opened one. An agent session's live read has a hash in place of the name and the description, and that hash is what goes back.</summary>
    /// <param name="live">The project as the live read answered it.</param>
    /// <param name="set">The new values by field name.</param>
    /// <returns>The body. The lead is its Linear id (two members may share a name) and a date is 'yyyy-MM-dd'.</returns>
    internal static ChangeLinearProjectBody Body(LinearProjectWriteView live, Dictionary<string, JsonElement> set)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(set);
        var opened = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in set.Keys)
        {
            var hash = field switch { LinearProjectFields.Name => live.NameSha256, LinearProjectFields.Description => live.DescriptionSha256, _ => null };
            if (hash is null)
            {
                opened[field] = LinearChangeFields.Json(LinearProjectFields.Live(live, field));
            }
            else
            {
                hashes[field] = hash;
            }
        }

        return new ChangeLinearProjectBody(opened, set, hashes.Count == 0 ? null : hashes);
    }
}
