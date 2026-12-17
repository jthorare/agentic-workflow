using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Features.GetProject;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Commands;

/// <summary>The opened values of 'sindri linear project edit': Linear's own values as Sindri stores them, read off the project's card, so an edit made in Linear since the last sync is a conflict.</summary>
internal static class LinearProjectOpened
{
    /// <summary>Reads the stored value of every field the edit changes.</summary>
    /// <param name="stored">The project's card, or null when it isn't on the Projects page.</param>
    /// <param name="fields">The names of the changed fields.</param>
    /// <returns>The values by field name. A field the card has no Linear value for is left out: the start date (never stored), and everything when Sindri holds no copy of the project.</returns>
    internal static Dictionary<string, JsonElement> Of(GetProjectResponse? stored, IEnumerable<string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var opened = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (stored?.Project.OpenIssues is null)   // why: a card has an issue count only when it was built from the stored Linear project; without one its name is the owner's
        {
            return opened;
        }

        foreach (var field in fields)
        {
            var (known, value) = Value(stored, field);
            if (known)
            {
                opened[field] = LinearChangeFields.Json(value);
            }
        }

        return opened;
    }

    private static (bool Known, string? Value) Value(GetProjectResponse stored, string field)
    {
        var card = stored.Project;
        return field switch
        {
            LinearProjectFields.Name => (true, card.Name),
            LinearProjectFields.Description => (true, card.Description ?? string.Empty),
            LinearProjectFields.Lead => Lead(stored),
            LinearProjectFields.TargetDate => (card.Origin == ProjectOrigin.Led || card.Target is null, card.Target?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),   // why: an attached card shows the owner's own target when Linear has none
            _ => (false, null),
        };
    }

    private static (bool Known, string? Value) Lead(GetProjectResponse stored)
    {
        if (stored.Project.Lead is not { } lead)
        {
            return (true, null);
        }

        var name = lead.You ? stored.Viewer : lead.Name;
        return (!string.IsNullOrWhiteSpace(name), name);
    }
}
