using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// The fields of a project edit (#4980): reads the request's field maps into comparable values, reads the same values off Linear's live project and builds the change. Every value is text: a date is 'yyyy-MM-dd', and null is a cleared
/// field. An absent description and an empty one are the same value.
/// </summary>
internal static class LinearProjectFields
{
    internal const string Name = "name";
    internal const string Description = "description";
    internal const string Lead = "lead";
    internal const string StartDate = "startDate";
    internal const string TargetDate = "targetDate";
    private const string DayFormat = "yyyy-MM-dd";

    private static readonly string[] _order = [Name, Description, Lead, StartDate, TargetDate];

    /// <summary>Reads one field map of a request.</summary>
    /// <param name="fields">Field name to value.</param>
    /// <param name="part">'set' or 'opened', for the message.</param>
    /// <returns>The values in the order the fields are listed in; SND-CLI-003 for a field that isn't one or a value of the wrong type.</returns>
    internal static Result<IReadOnlyList<KeyValuePair<string, string?>>> Read(IReadOnlyDictionary<string, JsonElement> fields, string part)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Keys.FirstOrDefault(static k => !_order.Contains(k, StringComparer.Ordinal)) is { } unknown)
        {
            return SindriErrors.InvalidInput.With($"{part}.{unknown} isn't a Linear project field (fix: use name, description, lead, startDate or targetDate)");
        }

        var values = new List<KeyValuePair<string, string?>>();
        foreach (var name in _order.Where(fields.ContainsKey))
        {
            if (Wrong(name, fields[name]) is { } reason)
            {
                return SindriErrors.InvalidInput.With($"{part}.{name} {reason}");
            }

            var text = fields[name].ValueKind == JsonValueKind.String ? fields[name].GetString() : null;
            values.Add(new KeyValuePair<string, string?>(name, name == Description ? text ?? string.Empty : text));
        }

        return values;
    }

    /// <summary>The value of <paramref name="name"/> on Linear's live project; the lead is their Linear id.</summary>
    /// <param name="live">The project as Linear has it.</param>
    /// <param name="name">A field name.</param>
    /// <returns>The value, in the form <see cref="Read"/> gives.</returns>
    internal static string? Live(LinearProjectView live, string name)
    {
        ArgumentNullException.ThrowIfNull(live);
        return Live(LinearProjectWriteView.Of(live), name);
    }

    /// <summary>The value of <paramref name="name"/> on the live read's answer. The CLI's opened values and the route's compare both come from here, so the two can't differ in form.</summary>
    /// <param name="live">The project as the live read answered it.</param>
    /// <param name="name">A field name.</param>
    /// <returns>The value, in the form <see cref="Read"/> gives.</returns>
    internal static string? Live(LinearProjectWriteView live, string name)
    {
        ArgumentNullException.ThrowIfNull(live);
        return name switch
        {
            Name => live.Name,
            Description => live.Description,
            Lead => live.LeadId,
            StartDate => Day(live.StartDate),
            TargetDate => Day(live.TargetDate),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "no such project field"),
        };
    }

    /// <summary>Builds the change Context sends.</summary>
    /// <param name="set">The new values; the lead is already a Linear id.</param>
    /// <returns>The change.</returns>
    internal static LinearProjectChange ToChange(IReadOnlyList<KeyValuePair<string, string?>> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var change = new LinearProjectChange();
        foreach (var (name, value) in set)
        {
            change = name switch
            {
                Name => change with { Name = LinearFieldChange.Set(value ?? string.Empty) },
                Description => change with { Description = LinearFieldChange.Set<string?>(string.IsNullOrEmpty(value) ? null : value) },
                Lead => change with { LeadId = LinearFieldChange.Set(Id(value)) },
                StartDate => change with { StartDate = LinearFieldChange.Set(Day(value)) },
                _ => change with { TargetDate = LinearFieldChange.Set(Day(value)) },
            };
        }

        return change;
    }

    private static string? Wrong(string name, JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            return name == Name ? "must be text" : element.ValueKind == JsonValueKind.Null ? null : "must be text or null";
        }

        return name switch
        {
            Name => string.IsNullOrWhiteSpace(element.GetString()) ? "must not be empty" : null,
            StartDate or TargetDate => Day(element.GetString()) is null ? "must be a day, yyyy-MM-dd, or null" : null,
            Lead => string.IsNullOrWhiteSpace(element.GetString()) ? "must be a member's name or Linear id, or null" : null,
            _ => null,
        };
    }

    private static ExternalId? Id(string? value) => value is null ? null : ExternalId.From(value);

    private static string? Day(DateOnly? value) => value?.ToString(DayFormat, CultureInfo.InvariantCulture);

    private static DateOnly? Day(string? value) => DateOnly.TryParseExact(value, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
