using System.Text.Json;
using Aw.Context.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// How Sindri's stored copy of a title or description may differ from Linear's own text (#6175). The clean that makes the copy drops link addresses, images, hidden text and secrets, so a copy sent back as the opened value
/// stays a conflict: sending it would delete those in Linear. Only line endings, and a title's runs of spaces, lose nothing.
/// </summary>
internal static class LinearStoredCopy
{
    /// <summary>A value as it is compared: a description with one kind of line ending, a title with single spaces.</summary>
    /// <param name="field">The field's name in the change.</param>
    /// <param name="value">The field's value.</param>
    /// <returns>The value to compare; any other field's as it is.</returns>
    public static object? Spelled(string field, object? value) => (field, value) switch
    {
        (LinearChangeFields.Description, string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal),
        (LinearChangeFields.Title, string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
        _ => value,
    };

    /// <summary>The fields of a conflict in which nobody changed Linear: the opened value is the stored copy of an issue Linear hasn't edited since, so the copy left something of Linear's text out.</summary>
    /// <param name="fields">The differing fields.</param>
    /// <param name="stored">The issue as the store serves it.</param>
    /// <param name="live">The issue as Linear has it now.</param>
    /// <returns>'title', 'description' or both, when every differing field is such a one; else null.</returns>
    public static string? LeftOut(IReadOnlyList<LinearFieldConflict> fields, GetLinearIssueResponse stored, LinearIssueView live) =>
        live.UpdatedAt == stored.UpdatedAt && fields.All(f => Copied(f, stored))
            ? string.Join(" and ", fields.Select(static f => f.Field))
            : null;

    private static bool Copied(LinearFieldConflict field, GetLinearIssueResponse stored)
    {
        var copy = field.Field switch
        {
            LinearChangeFields.Title => stored.Title,
            LinearChangeFields.Description => stored.Description,
            _ => null,
        };
        return copy is not null && field.Opened.ValueKind == JsonValueKind.String && field.Opened.ValueEquals(copy);
    }
}
