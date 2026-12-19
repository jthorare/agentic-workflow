using System.Text.Json;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Commands;

/// <summary>The opened values of 'sindri linear project edit' (#5489): Linear's own values, read live just before the send, so only a change somebody made in Linear between that read and the change route's own is a conflict.</summary>
internal static class LinearProjectOpened
{
    /// <summary>Reads Linear's value of every field the edit changes.</summary>
    /// <param name="live">The project as Linear has it now (GET /sindri/linear/projects/{project}).</param>
    /// <param name="fields">The names of the changed fields.</param>
    /// <returns>The values by field name, one for every field: Linear has a value, or none, for each. The lead is its Linear id (two members may share a name), a date is 'yyyy-MM-dd', and no value is null.</returns>
    internal static Dictionary<string, JsonElement> Of(LinearProjectWriteView live, IEnumerable<string> fields)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(fields);
        var opened = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            opened[field] = LinearChangeFields.Json(LinearProjectFields.Live(live, field));
        }

        return opened;
    }
}
