using Aw.Context.Core.Linear;
using Aw.Context.Core.Sync;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Whether an opened title or description that differs from Linear's live text is only Sindri's cleaned copy of it (#6175). The store reduces a link or an HTML entity, so that copy never equals Linear's own text;
/// Linear's time of the last edit being the stored one says nobody edited the issue since the copy was read.
/// </summary>
internal static class LinearStoredCopy
{
    /// <summary>Whether the difference in one field is no change of Linear's.</summary>
    /// <param name="field">The field's name in the change.</param>
    /// <param name="opened">The value the edit opened with.</param>
    /// <param name="stored">The issue as the store serves it.</param>
    /// <param name="live">The issue as Linear has it now.</param>
    /// <returns>True when the opened value is the stored text of an issue Linear hasn't edited since.</returns>
    public static bool Unedited(string field, object? opened, GetLinearIssueResponse stored, LinearIssueView live) =>
        live.UpdatedAt == stored.UpdatedAt
        && !Withheld(stored)
        && opened is string text
        && field switch
        {
            LinearChangeFields.Title => string.Equals(text, stored.Title, StringComparison.Ordinal),
            LinearChangeFields.Description => string.Equals(text, stored.Description, StringComparison.Ordinal),
            _ => false,
        };

    // why: nobody was shown a withheld text (the title is then the record's key), so an edit must not replace it unseen
    private static bool Withheld(GetLinearIssueResponse stored) =>
        string.Equals(stored.Title, stored.Record, StringComparison.Ordinal) || string.Equals(stored.Description, RecordBatches.WithheldComment, StringComparison.Ordinal);
}
