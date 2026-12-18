namespace Aw.Packets.Testing;

/// <summary>
/// Synthetic scope.json files for the scoping kind: a made-up notes project exported from a tracker. The digests are
/// SHA-256 over the canonical JSON of '{"exclusions":[...],"requirements":[...]}' and are pinned here on purpose, so a
/// change to how the checks compute them fails a test instead of moving silently.
/// </summary>
internal static class ScopeFixtures
{
    /// <summary>The original export's digest (three requirements, one exclusion).</summary>
    public const string OriginalDigest = "sha256:82b2aa21ce44a8c7522b25bc44aaa77bf933e5a4eefd7fed12f9a8fe6690ee2e";

    /// <summary>The effective digest after <see cref="Amended"/>'s one approved amendment.</summary>
    public const string AmendedDigest = "sha256:578d021a5216aa4068dc3e8c9626eb487f63b4084dd2f4cdb228efcf02c9038d";

    /// <summary>The digest of an empty scope (no requirements, no exclusions).</summary>
    public const string EmptyDigest = "sha256:30e8ee1181bead693097fd75dcf505a356cfbcc5efafd5e1f8b5e8a03b478b2e";

    /// <summary>The digest of the original rewritten in place so REQ-2 reads like the amendment.</summary>
    public const string RewrittenDigest = "sha256:5ba4edf9f94f9e040d4ba399755605d580ba31ea54a32d73172be79b88f198d6";

    /// <summary>The original requirements block.</summary>
    public const string OriginalRequirements =
        "\"requirements\": [\n" +
        "      { \"id\": \"REQ-1\", \"text\": \"A saved note survives a reload.\" },\n" +
        "      { \"id\": \"REQ-2\", \"text\": \"Two tabs editing one note never lose an edit.\" },\n" +
        "      { \"id\": \"REQ-3\", \"text\": \"An empty note list shows the empty state.\" }\n" +
        "    ]";

    /// <summary>One approved amendment: REQ-2 is edited and REQ-4 is added.</summary>
    public const string OneAmendment =
        "[\n" +
        "    {\n" +
        "      \"seq\": 1, \"reason\": \"Owner chose a visible conflict over last-write-wins.\",\n" +
        "      \"approval\": { \"by\": \"owner\", \"at\": \"2026-12-02T10:00:00Z\" },\n" +
        "      \"changes\": [\n" +
        "        { \"op\": \"edit\", \"id\": \"REQ-2\", \"text\": \"Two tabs editing one note show a conflict instead of losing an edit.\" },\n" +
        "        { \"op\": \"add\", \"id\": \"REQ-4\", \"text\": \"A deleted note can be restored for 7 days.\" }\n" +
        "      ]\n" +
        "    }\n" +
        "  ]";

    /// <summary>The original export, approved, with no amendments.</summary>
    public static string Gold => Scope(OriginalRequirements, OriginalDigest, "[]", OriginalDigest);

    /// <summary>The original export plus <see cref="OneAmendment"/>.</summary>
    public static string Amended => Scope(OriginalRequirements, OriginalDigest, OneAmendment, AmendedDigest);

    /// <summary>A scope.json with the given parts; everything else is the gold export's.</summary>
    /// <param name="requirements">The original's "requirements": [...] member.</param>
    /// <param name="originalDigest">The original's recorded digest.</param>
    /// <param name="amendments">The amendments array.</param>
    /// <param name="effectiveDigest">The recorded effective digest.</param>
    /// <returns>The file's text.</returns>
    public static string Scope(string requirements, string originalDigest, string amendments, string effectiveDigest) =>
        "{\n" +
        "  \"schemaVersion\": 1,\n" +
        "  \"source\": { \"system\": \"linear\", \"project\": \"proj-synthetic-notes\" },\n" +
        "  \"original\": {\n" +
        "    \"revision\": \"rev-1\", \"capturedAt\": \"2026-12-01T09:00:00Z\",\n" +
        "    \"approval\": { \"by\": \"owner\", \"at\": \"2026-12-01T09:30:00Z\" },\n" +
        "    " + requirements + ",\n" +
        "    \"exclusions\": [\"Offline editing.\"],\n" +
        "    \"digest\": \"" + originalDigest + "\"\n" +
        "  },\n" +
        "  \"amendments\": " + amendments + ",\n" +
        "  \"effectiveDigest\": \"" + effectiveDigest + "\"\n" +
        "}\n";
}
