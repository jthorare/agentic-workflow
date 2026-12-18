using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aw.Packets.Core.Kinds.Scoping;

/// <summary>Small readers the scope.json checks share: typed members, required text, times, digests and ids.</summary>
internal static partial class ScopeJson
{
    /// <summary>The member when it exists with the given kind; null otherwise.</summary>
    public static JsonElement? Member(JsonElement element, string name, JsonValueKind kind) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : null;

    /// <summary>The member's text when it is a string; null otherwise.</summary>
    public static string? Text(JsonElement element, string name) =>
        Member(element, name, JsonValueKind.String) is { } value ? value.GetString() : null;

    /// <summary>The member's text, or empty; for a member the schema rule already proved is a string.</summary>
    public static string Checked(JsonElement element, string name) => Text(element, name) ?? string.Empty;

    /// <summary>True when the member is non-blank text.</summary>
    public static bool HasText(JsonElement element, string name) => Text(element, name) is { } text && text.Trim().Length > 0;

    /// <summary>True when the member is an RFC 3339 time: a 'T', seconds and a 'Z' or numeric offset (no date-only or locale form).</summary>
    public static bool IsTime(JsonElement element, string name) =>
        Text(element, name) is { } text && Rfc3339.IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    /// <summary>True when the member is 'sha256:' and 64 lowercase hex digits.</summary>
    public static bool IsDigest(JsonElement element, string name) => Text(element, name) is { } text && DigestShape.IsMatch(text);

    /// <summary>True when the text is a stable requirement id like REQ-1.</summary>
    public static bool IsRequirementId(string? id) => id is not null && RequirementId.IsMatch(id);

    /// <summary>True when the object holds an approval: exactly a non-blank 'by' and an RFC 3339 'at'.</summary>
    public static bool Approved(JsonElement owner) =>
        Member(owner, "approval", JsonValueKind.Object) is { } approval
        && HasText(approval, "by")
        && IsTime(approval, "at")
        && approval.EnumerateObject().All(static p => string.Equals(p.Name, "by", StringComparison.Ordinal) || string.Equals(p.Name, "at", StringComparison.Ordinal));

    /// <summary>A path's position, 'list[index]'.</summary>
    public static string Position(string list, int index) => $"{list}[{index.ToString(CultureInfo.InvariantCulture)}]";

    /// <summary>One failure per field the object holds that the schema doesn't list.</summary>
    public static IEnumerable<(string Where, string Message, string Fix)> Unknown(JsonElement element, string where, string[] allowed) =>
        element.EnumerateObject()
            .Where(p => !allowed.Contains(p.Name, StringComparer.Ordinal))
            .Select(p => where.Length == 0 ? p.Name : $"{where}.{p.Name}")
            .Select(static path => (path, $"{path} is not a field of scope.json.", $"Remove {path}."));

    /// <summary>One failure when the member is missing or blank.</summary>
    public static IEnumerable<(string Where, string Message, string Fix)> RequiredText(JsonElement element, string where, string name, string fix) =>
        HasText(element, name) ? [] : [($"{where}.{name}", $"{where}.{name} is missing or empty.", fix)];

    [GeneratedRegex("^[A-Z][A-Z0-9]*-[1-9][0-9]*\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RequirementId { get; }

    [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})\\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Rfc3339 { get; }

    [GeneratedRegex("^sha256:[0-9a-f]{64}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DigestShape { get; }
}
