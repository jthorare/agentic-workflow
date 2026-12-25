using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The way on after 'linear edit' met a conflict (#6175). The verb asks the route again with opened values Linear can't hold, so the refusal carries Linear's own title or description (fenced for a session) and nothing is
/// written. It prints that text and a code of exactly that text; no code when the text shown to a session has less than Linear's. The same edit with '--over &lt;code&gt;' asks the same way first and writes only when Linear's text still has that code, with that text as the opened value.
/// </summary>
internal static class LinearEditConflict
{
    /// <summary>The opened value no text in Linear equals.</summary>
    public const string Unmatchable = "\0";

    /// <summary>True when the text read holds a part nobody was shown: the store withheld it, or redacted a secret from it.</summary>
    /// <param name="read">The issue as the store serves it.</param>
    /// <param name="opened">The stored values of the fields being edited.</param>
    /// <returns>Whether Linear's text must be neither printed nor replaced.</returns>
    public static bool Hidden(GetLinearIssueResponse read, IReadOnlyDictionary<string, JsonElement> opened) =>
        read.Title.Contains(read.Record, StringComparison.Ordinal)   // why: a withheld record is stored with its key as the title
        || opened.Values.Any(static v => v.GetString() is { } text && (text.Contains("[REDACTED:", StringComparison.Ordinal) || text.Contains(RecordBatches.WithheldComment, StringComparison.Ordinal)));

    /// <summary>Whether a refusal carries a title or a description of Linear's.</summary>
    /// <param name="error">The route's refusal.</param>
    /// <returns>True for a conflict in one of them.</returns>
    public static bool Concerns(Error error) => Shown(error).Count > 0;

    /// <summary>The opened values for the write.</summary>
    /// <param name="error">The refusal of the values Linear can't hold.</param>
    /// <param name="code">The code given with '--over'.</param>
    /// <param name="hidden">What <see cref="Hidden"/> said.</param>
    /// <returns>Linear's text of each field, or null when the code isn't that of this text or the text must not be replaced.</returns>
    public static Dictionary<string, JsonElement>? Confirmed(Error error, string code, bool hidden)
    {
        var linear = Shown(error);
        return linear.Count == 0 || hidden || Shortened(error) || Secret(linear) || !string.Equals(Code(linear), code, StringComparison.Ordinal)
            ? null
            : linear.ToDictionary(static f => f.Field, static f => f.Text, StringComparer.Ordinal);
    }

    /// <summary>The refusal of an '--over' that wrote nothing, in the verb's words: the route's own says Linear changed the issue, which the unmatchable values can't tell.</summary>
    /// <param name="key">The issue.</param>
    /// <param name="refusal">The refusal of the values Linear can't hold.</param>
    /// <returns>The same error with what was checked as its message.</returns>
    public static Error Unconfirmed(string key, Error refusal) => refusal with { Message = $"{key}: nothing was sent; --over doesn't confirm the text Linear has now" };

    /// <summary>The lines to print under a conflict.</summary>
    /// <param name="error">The refusal of the values Linear can't hold.</param>
    /// <param name="hidden">What <see cref="Hidden"/> said.</param>
    /// <returns>Linear's text and the way on, or null when the refusal shows no title or description.</returns>
    public static string? Help(Error error, bool hidden)
    {
        var linear = Shown(error);
        if (linear.Count == 0)
        {
            return null;
        }

        if (Shortened(error))
        {
            return "what was shown leaves out some of Linear's text, so this edit can't be sent from here (fix: edit it in Linear)";
        }

        if (hidden || Secret(linear))
        {
            return "Linear's text has a secret or a withheld part, so this edit can't be sent from here (fix: edit it in Linear)";
        }

        var help = new StringBuilder();
        foreach (var (field, text) in linear)
        {
            var shown = SafeText.Escape(text.GetString()!.Replace("\r\n", "\n", StringComparison.Ordinal)).Replace("\r", "\\x0D", StringComparison.Ordinal);   // why: Shown keeps strings only
            _ = help.Append(field).Append(" in Linear now:\n").Append(shown).Append('\n');
        }

        return help.Append("to put yours in its place, run the same edit again with --over ").Append(Code(linear)).Append(" (what yours leaves out is deleted in Linear)").ToString();
    }

    private static bool Shortened(Error error) => error.Extensions?.Any(static m => string.Equals(m.Key, "shortened", StringComparison.Ordinal)) == true;

    private static List<(string Field, JsonElement Text)> Shown(Error error)
    {
        var fields = error.Extensions?.FirstOrDefault(static m => string.Equals(m.Key, "fields", StringComparison.Ordinal)).Value;
        return fields is not { ValueKind: JsonValueKind.Array } list
            ? []
            : [.. list.EnumerateArray()
                .Select(static f => (Field: f.GetProperty("field").GetString()!, Text: f.GetProperty("linear")))   // why: the route names every field
                .Where(static f => f.Text.ValueKind == JsonValueKind.String && (string.Equals(f.Field, "title", StringComparison.Ordinal) || string.Equals(f.Field, "description", StringComparison.Ordinal)))];
    }

    // why: the clean drops link addresses and comments before it redacts, so a secret in one leaves no mark in the stored copy. A session's text is fenced and escaped, so it is checked as Linear holds it
    private static bool Secret(List<(string Field, JsonElement Text)> linear) =>
        linear.Exists(static f => Redactor.Default.Scrub(Plain(f.Text.GetString()!)).Outcome != ScrubOutcome.Clean);   // why: Shown keeps strings only

    private static string Plain(string text) => UntrustedFence.Unwrap("sindri:linear", text) ?? text;

    private static string Code(List<(string Field, JsonElement Text)> linear) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0', linear.Select(static f => f.Field + '\0' + f.Text.GetString())))))[..12];
}
