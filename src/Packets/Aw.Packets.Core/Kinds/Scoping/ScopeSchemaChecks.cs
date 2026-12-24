using System.Text.Json;
using static Aw.Packets.Core.Kinds.Scoping.ScopeJson;

namespace Aw.Packets.Core.Kinds.Scoping;

/// <summary>PKT-SCP-007: scope.json's schema (version 1). The approvals are PKT-SCP-008's, so a missing one is a lineage failure.</summary>
internal static class ScopeSchemaChecks
{
    private static readonly string[] _rootFields = ["$schema", "schemaVersion", "source", "original", "amendments", "effectiveDigest"];
    private static readonly string[] _sourceFields = ["system", "project"];
    private static readonly string[] _originalFields = ["unavailable", "revision", "capturedAt", "approval", "requirements", "exclusions", "digest"];
    private static readonly string[] _requirementFields = ["id", "text"];
    private static readonly string[] _amendmentFields = ["seq", "reason", "approval", "changes"];
    private static readonly string[] _changeFields = ["op", "id", "text"];

    /// <summary>Every schema failure, by path.</summary>
    public static IEnumerable<(string Where, string Message, string Fix)> Failures(JsonElement root)
    {
        var version = Member(root, "schemaVersion", JsonValueKind.Number) is { } v && v.TryGetInt32(out var n) && n == 1;
        IEnumerable<(string, string, string)> head = version
            ? []
            : [("schemaVersion", "schemaVersion is not 1; this build reads scope.json version 1.", "Write schemaVersion 1, or read the packet with the build that wrote it.")];
        IEnumerable<(string, string, string)> tail = IsDigest(root, "effectiveDigest")
            ? []
            : [("effectiveDigest", "effectiveDigest is missing or not sha256:<64 lowercase hex>.", "Record the digest of the original with every amendment applied.")];
        return Unknown(root, string.Empty, _rootFields).Concat(head).Concat(Source(root)).Concat(Original(root)).Concat(Amendments(root)).Concat(tail);
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Source(JsonElement root) =>
        Member(root, "source", JsonValueKind.Object) is { } source
            ? Unknown(source, "source", _sourceFields)
                .Concat(RequiredText(source, "source", "system", "Name the tracker, for example linear."))
                .Concat(RequiredText(source, "source", "project", "Record the tracker's project id."))
            : [("source", "source is missing or not an object.", "Record the tracker the brief came from: { \"system\", \"project\" }.")];

    private static IEnumerable<(string Where, string Message, string Fix)> Original(JsonElement root)
    {
        if (Member(root, "original", JsonValueKind.Object) is not { } original)
        {
            return [("original", "original is missing or not an object.", "Record the original export: revision, approval, requirements, exclusions and digest.")];
        }

        var unavailable = Member(original, "unavailable", JsonValueKind.True) is not null;
        return Unknown(original, "original", _originalFields)
            .Concat(Availability(original, unavailable))
            .Concat(Requirements(original, unavailable))
            .Concat(Exclusions(original))
            .Concat(IsDigest(original, "digest") ? [] : [("original.digest", "original.digest is missing or not sha256:<64 lowercase hex>.", "Record the digest of the original requirements and exclusions.")]);
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Availability(JsonElement original, bool unavailable)
    {
        if (original.TryGetProperty("unavailable", out var flag) && flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            yield return ("original.unavailable", "original.unavailable is not true or false.", "Write true only when the original export can't be read, and get the owner's approval for it.");
        }

        if (unavailable)
        {
            yield break;
        }

        foreach (var failure in RequiredText(original, "original", "revision", "Record the tracker revision the export was taken at."))
        {
            yield return failure;
        }

        if (!IsTime(original, "capturedAt"))
        {
            yield return ("original.capturedAt", "original.capturedAt is missing or not an RFC 3339 time.", "Record when the export was taken, as an RFC 3339 time.");
        }
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Exclusions(JsonElement original) =>
        Member(original, "exclusions", JsonValueKind.Array) is { } exclusions && exclusions.EnumerateArray().All(static e => e.ValueKind == JsonValueKind.String)
            ? []
            : [("original.exclusions", "original.exclusions is missing or holds something other than text.", "List what the brief leaves out, as text; [] when nothing.")];

    private static IEnumerable<(string Where, string Message, string Fix)> Requirements(JsonElement original, bool unavailable)
    {
        if (Member(original, "requirements", JsonValueKind.Array) is not { } list)
        {
            return [("original.requirements", "original.requirements is missing or not an array.", "List the original requirements as { \"id\", \"text\" }.")];
        }

        return unavailable && list.GetArrayLength() > 0
            ? [("original.requirements", "original.unavailable is true but original.requirements is not empty.", "Leave an unavailable original empty; add requirements through approved amendments.")]
            : RequirementItems(list);
    }

    private static IEnumerable<(string Where, string Message, string Fix)> RequirementItems(JsonElement list)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var item in list.EnumerateArray())
        {
            var where = Position("original.requirements", index++);
            if (item.ValueKind != JsonValueKind.Object)
            {
                yield return (where, $"{where} is not an object.", "Write each requirement as { \"id\", \"text\" }.");
                continue;
            }

            foreach (var failure in Unknown(item, where, _requirementFields).Concat(RequiredText(item, where, "text", "Copy the requirement's text from the export.")))
            {
                yield return failure;
            }

            var id = Text(item, "id");
            if (!IsRequirementId(id))
            {
                yield return ($"{where}.id", $"{where}.id is not a stable requirement id like REQ-1.", "Give the requirement an id of capital letters, a dash and a number, and keep it for life.");
            }
            else if (!seen.Add(Checked(item, "id")))
            {
                yield return ($"{where}.id", $"{where}.id '{id}' is used more than once.", "Give every requirement its own id.");
            }
        }
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Amendments(JsonElement root)
    {
        if (Member(root, "amendments", JsonValueKind.Array) is not { } amendments)
        {
            return [("amendments", "amendments is missing or not an array.", "Write amendments: [] when the owner approved none.")];
        }

        return amendments.EnumerateArray().SelectMany(static (a, i) => Amendment(a, Position("amendments", i)));
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Amendment(JsonElement amendment, string where)
    {
        if (amendment.ValueKind != JsonValueKind.Object)
        {
            return [(where, $"{where} is not an object.", "Write each amendment as { \"seq\", \"reason\", \"approval\", \"changes\" }.")];
        }

        IEnumerable<(string, string, string)> seq = Member(amendment, "seq", JsonValueKind.Number) is { } s && s.TryGetInt32(out _)
            ? []
            : [($"{where}.seq", $"{where}.seq is missing or not a whole number.", "Number the amendments 1, 2, 3 in the order the owner approved them.")];
        IEnumerable<(string, string, string)> changes = Member(amendment, "changes", JsonValueKind.Array) is { } list && list.GetArrayLength() > 0
            ? list.EnumerateArray().SelectMany((c, i) => Change(c, Position($"{where}.changes", i)))
            : [($"{where}.changes", $"{where}.changes is missing or empty.", "List at least one add, edit or remove.")];
        return Unknown(amendment, where, _amendmentFields).Concat(RequiredText(amendment, where, "reason", "Say why the owner changed the scope.")).Concat(seq).Concat(changes);
    }

    private static IEnumerable<(string Where, string Message, string Fix)> Change(JsonElement change, string where)
    {
        if (change.ValueKind != JsonValueKind.Object)
        {
            yield return (where, $"{where} is not an object.", "Write each change as { \"op\", \"id\", \"text\" }.");
            yield break;
        }

        foreach (var failure in Unknown(change, where, _changeFields))
        {
            yield return failure;
        }

        var op = Checked(change, "op");
        var removes = string.Equals(op, "remove", StringComparison.Ordinal);
        if (!removes && !string.Equals(op, "add", StringComparison.Ordinal) && !string.Equals(op, "edit", StringComparison.Ordinal))
        {
            yield return ($"{where}.op", $"{where}.op is not add, edit or remove.", "Use add, edit or remove.");
        }

        if (!IsRequirementId(Text(change, "id")))
        {
            yield return ($"{where}.id", $"{where}.id is not a stable requirement id like REQ-1.", "Name the requirement the change is about.");
        }

        foreach (var failure in ChangeText(change, where, removes))
        {
            yield return failure;
        }
    }

    private static IEnumerable<(string Where, string Message, string Fix)> ChangeText(JsonElement change, string where, bool removes)
    {
        if (removes && change.TryGetProperty("text", out _))
        {
            return [($"{where}.text", $"{where} removes a requirement but carries text.", "Drop text from a remove.")];
        }

        return removes || HasText(change, "text") ? [] : [($"{where}.text", $"{where}.text is missing or empty.", "Write the requirement's new text.")];
    }
}
