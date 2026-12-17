using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Packets.Core.Checks;
using Aw.Packets.Core.Digest;

namespace Aw.Packets.Core.Kinds.Scoping;

/// <summary>
/// scope.json, the frozen tracker brief (PKT-SCP-007, PKT-SCP-008). The original export and the owner's approved
/// amendments stay separate: the original keeps its own digest, and the effective digest is the original with every
/// amendment applied in order. Comparing the frozen brief with the tracker's current source is Sindri's job; these
/// checks read only the file.
/// </summary>
public static partial class ScopingChecks
{
    private const string ScopeFile = "scope.json";

    /// <summary>
    /// Computes a scope digest: 'sha256:' and the lowercase hex of the canonical JSON (<see cref="PacketDigest.Canonical"/>)
    /// of '{"exclusions":[...],"requirements":[{"id","text"}...]}'.
    /// </summary>
    /// <param name="requirements">The requirements, in order, as (id, text).</param>
    /// <param name="exclusions">The exclusions, in order.</param>
    /// <returns>The digest.</returns>
    public static string ScopeDigest(IEnumerable<(string Id, string Text)> requirements, IEnumerable<string> exclusions)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(exclusions);
        var document = new JsonObject
        {
            ["exclusions"] = new JsonArray([.. exclusions.Select(static e => (JsonNode?)JsonValue.Create(e))]),
            ["requirements"] = new JsonArray([.. requirements.Select(static r => (JsonNode?)new JsonObject { ["id"] = r.Id, ["text"] = r.Text })]),
        };
        return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(PacketDigest.Canonical(document)));
    }

    private static void ScopeChecks(ScopingFiles files, HashSet<string> malformed, CheckList checks)
    {
        if (!files.Present.TryGetValue(ScopeFile, out var bytes) || malformed.Contains(ScopeFile))
        {
            var why = files.Present.ContainsKey(ScopeFile)
                ? "scope.json is not well formed, so its schema and lineage can't be checked"
                : "the packet has no scope.json (it predates the frozen tracker brief), so there is no brief to check";
            checks.Unchecked(ScopingRules.ScopeSchema, why);
            checks.Unchecked(ScopingRules.ScopeLineage, why);
            return;
        }

        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        var schema = ScopeSchemaChecks.Failures(root).ToList();
        checks.Rule(ScopingRules.ScopeSchema, "scope.json matches its schema", schema.Select(static f => ($"scope.json {f.Where}", f.Message, f.Fix)));
        if (schema.Count > 0)
        {
            checks.Unchecked(ScopingRules.ScopeLineage, "scope.json doesn't match its schema, so its lineage can't be checked");
            return;
        }

        checks.Rule(
            ScopingRules.ScopeLineage,
            "scope.json's original, approved amendments and effective digest agree",
            ScopeLineageChecks.Failures(root).Select(static f => ($"scope.json {f.Where}", f.Message, f.Fix)));
    }
}
