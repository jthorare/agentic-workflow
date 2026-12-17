using Aw.Packets.App.Features.FreezeScopingPacket;
using Aw.Packets.App.Features.VerifyPacket;
using Aw.Packets.Core.Checks;
using Aw.Packets.Core.Digest;
using Aw.Packets.Core.Hashing;
using Aw.Packets.Core.Kinds.Scoping;
using Aw.Packets.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Packets.Tests.Scoping;

/// <summary>
/// scope.json, the frozen tracker brief (PKT-SCP-007 shape, PKT-SCP-008 lineage): the original export and its approved
/// amendments stay separate, both digests are recomputed, and a frozen brief can't be rewritten to match a newer source.
/// </summary>
public sealed class ScopeFileTests
{
    private const string Scope = "scope.json";

    private static async Task<IReadOnlyList<CheckResult>> Run(string? scope)
    {
        var builder = A.ScopingPacket();
        if (scope is not null)
        {
            _ = builder.With(Scope, scope);
        }

        var read = await new InMemoryScopingPacketSource().With("pkt", builder.Build()).Read("pkt", CancellationToken.None);
        return ScopingChecks.Run(read.Value, PacketFiles.Json);
    }

    private static CheckResult Only(IEnumerable<CheckResult> checks, string rule, CheckState state) =>
        Assert.Single(checks, c => c.Rule == rule && c.State == state);

    private static List<CheckResult> Failures(IEnumerable<CheckResult> checks, string rule) =>
        [.. checks.Where(c => c.Rule == rule && c.State == CheckState.Fail)];

    [Fact, Trait("Lane", "unit")]
    public async Task The_gold_scope_passes_both_scope_rules()
    {
        var checks = await Run(ScopeFixtures.Gold);

        _ = Only(checks, ScopingRules.ScopeSchema, CheckState.Pass);
        _ = Only(checks, ScopingRules.ScopeLineage, CheckState.Pass);
        Assert.DoesNotContain(checks, static c => c.State == CheckState.Fail);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task OriginalScopeSurvivesAmendment_keeps_the_original_digest_and_checks_the_effective_one()
    {
        var checks = await Run(ScopeFixtures.Amended);

        _ = Only(checks, ScopingRules.ScopeLineage, CheckState.Pass);
        Assert.Contains($"\"digest\": \"{ScopeFixtures.OriginalDigest}\"", ScopeFixtures.Amended, StringComparison.Ordinal);
        Assert.NotEqual(ScopeFixtures.OriginalDigest, ScopeFixtures.AmendedDigest, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_original_edited_without_an_amendment_fails_the_original_digest()
    {
        var edited = ScopeFixtures.Gold.Replace("never lose an edit.", "show a conflict instead of losing an edit.", StringComparison.Ordinal);

        var failure = Assert.Single(Failures(await Run(edited), ScopingRules.ScopeLineage));

        Assert.Equal("scope.json original.digest", failure.Subject);
        Assert.False(string.IsNullOrEmpty(failure.Fix));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_amendment_without_an_approval_fails()
    {
        var unapproved = ScopeFixtures.Amended.Replace("\"approval\": { \"by\": \"owner\", \"at\": \"2026-12-02T10:00:00Z\" },", string.Empty, StringComparison.Ordinal);

        var failures = Failures(await Run(unapproved), ScopingRules.ScopeLineage);

        Assert.Contains(failures, static f => f.Subject == "scope.json amendments[0].approval");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_approval_with_no_signer_or_time_fails()
    {
        var blank = ScopeFixtures.Amended.Replace("{ \"by\": \"owner\", \"at\": \"2026-12-02T10:00:00Z\" }", "{ \"by\": \"\", \"at\": \"soon\" }", StringComparison.Ordinal);

        var failures = Failures(await Run(blank), ScopingRules.ScopeLineage);

        Assert.Contains(failures, static f => f.Subject == "scope.json amendments[0].approval");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("2026-12-02")]
    [InlineData("12/02/2026")]
    [InlineData("Dec 2 2026")]
    [InlineData("2026-12-02T10:00:00")]
    [InlineData("2026-12-02 10:00:00Z")]
    public async Task An_approval_time_that_is_not_RFC_3339_with_an_offset_fails(string at)
    {
        var loose = ScopeFixtures.Amended.Replace("\"at\": \"2026-12-02T10:00:00Z\"", $"\"at\": \"{at}\"", StringComparison.Ordinal);

        var failures = Failures(await Run(loose), ScopingRules.ScopeLineage);

        Assert.Contains(failures, static f => f.Subject == "scope.json amendments[0].approval");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("2026-12-02T10:00:00+02:00")]
    [InlineData("2026-12-02T10:00:00.123Z")]
    public async Task An_approval_time_with_an_offset_or_fraction_passes(string at)
    {
        var strict = ScopeFixtures.Amended.Replace("\"at\": \"2026-12-02T10:00:00Z\"", $"\"at\": \"{at}\"", StringComparison.Ordinal);

        _ = Only(await Run(strict), ScopingRules.ScopeLineage, CheckState.Pass);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Amendments_must_be_numbered_from_1_in_order()
    {
        var renumbered = ScopeFixtures.Amended.Replace("\"seq\": 1", "\"seq\": 2", StringComparison.Ordinal);

        var failures = Failures(await Run(renumbered), ScopingRules.ScopeLineage);

        Assert.Contains(failures, static f => f.Subject == "scope.json amendments[0].seq");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("{ \"op\": \"edit\", \"id\": \"REQ-9\", \"text\": \"x\" }", "scope.json amendments[0].changes[0]")]
    [InlineData("{ \"op\": \"remove\", \"id\": \"REQ-9\" }", "scope.json amendments[0].changes[0]")]
    [InlineData("{ \"op\": \"add\", \"id\": \"REQ-1\", \"text\": \"x\" }", "scope.json amendments[0].changes[0]")]
    public async Task A_change_must_name_a_live_id_or_add_a_new_one(string change, string subject)
    {
        var amendment = "[ { \"seq\": 1, \"reason\": \"r\", \"approval\": { \"by\": \"owner\", \"at\": \"2026-12-02T10:00:00Z\" }, \"changes\": [ " + change + " ] } ]";
        var scope = ScopeFixtures.Scope(ScopeFixtures.OriginalRequirements, ScopeFixtures.OriginalDigest, amendment, ScopeFixtures.OriginalDigest);

        var failures = Failures(await Run(scope), ScopingRules.ScopeLineage);

        Assert.Contains(failures, f => f.Subject == subject);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_removed_id_is_never_reused()
    {
        var amendments =
            "[ { \"seq\": 1, \"reason\": \"r\", \"approval\": { \"by\": \"owner\", \"at\": \"2026-12-02T10:00:00Z\" }, \"changes\": [ { \"op\": \"remove\", \"id\": \"REQ-3\" } ] },\n" +
            "  { \"seq\": 2, \"reason\": \"r\", \"approval\": { \"by\": \"owner\", \"at\": \"2026-12-03T10:00:00Z\" }, \"changes\": [ { \"op\": \"add\", \"id\": \"REQ-3\", \"text\": \"x\" } ] } ]";
        var scope = ScopeFixtures.Scope(ScopeFixtures.OriginalRequirements, ScopeFixtures.OriginalDigest, amendments, ScopeFixtures.OriginalDigest);

        var failures = Failures(await Run(scope), ScopingRules.ScopeLineage);

        Assert.Contains(failures, static f => f.Subject == "scope.json amendments[1].changes[0]");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_effective_digest_fails()
    {
        var stale = ScopeFixtures.Scope(ScopeFixtures.OriginalRequirements, ScopeFixtures.OriginalDigest, ScopeFixtures.OneAmendment, ScopeFixtures.OriginalDigest);

        var failure = Assert.Single(Failures(await Run(stale), ScopingRules.ScopeLineage));

        Assert.Equal("scope.json effectiveDigest", failure.Subject);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("\"id\": \"REQ-3\"", "\"id\": \"REQ-1\"", "scope.json original.requirements[2].id")]
    [InlineData("\"id\": \"REQ-3\"", "\"id\": \"req three\"", "scope.json original.requirements[2].id")]
    [InlineData("\"system\": \"linear\"", "\"system\": \"\"", "scope.json source.system")]
    [InlineData("\"project\": \"proj-synthetic-notes\"", "\"project\": \"\"", "scope.json source.project")]
    [InlineData("\"revision\": \"rev-1\",", "", "scope.json original.revision")]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2", "scope.json schemaVersion")]
    [InlineData("\"exclusions\": [\"Offline editing.\"]", "\"exclusions\": [\"Offline editing.\"], \"notes\": \"x\"", "scope.json original.notes")]
    public async Task A_scope_that_breaks_its_schema_fails_PKT_SCP_007_and_leaves_lineage_unchecked(string from, string to, string subject)
    {
        var checks = await Run(ScopeFixtures.Gold.Replace(from, to, StringComparison.Ordinal));

        Assert.Contains(Failures(checks, ScopingRules.ScopeSchema), f => f.Subject == subject);
        _ = Only(checks, ScopingRules.ScopeLineage, CheckState.Unchecked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unavailable_original_passes_only_as_an_approved_empty_scope()
    {
        const string Original = "\"original\": {\n    \"unavailable\": true,\n    \"approval\": { \"by\": \"owner\", \"at\": \"2026-12-01T09:30:00Z\" },\n    \"requirements\": [],\n    \"exclusions\": [],\n    \"digest\": \"" + ScopeFixtures.EmptyDigest + "\"\n  }";
        var confirmed = "{\n  \"schemaVersion\": 1,\n  \"source\": { \"system\": \"linear\", \"project\": \"proj-synthetic-notes\" },\n  " + Original + ",\n  \"amendments\": [],\n  \"effectiveDigest\": \"" + ScopeFixtures.EmptyDigest + "\"\n}\n";
        var unconfirmed = confirmed.Replace("\"approval\": { \"by\": \"owner\", \"at\": \"2026-12-01T09:30:00Z\" },", string.Empty, StringComparison.Ordinal);

        var passed = await Run(confirmed);
        var held = await Run(unconfirmed);

        _ = Only(passed, ScopingRules.ScopeSchema, CheckState.Pass);
        _ = Only(passed, ScopingRules.ScopeLineage, CheckState.Pass);
        Assert.Contains(Failures(held, ScopingRules.ScopeLineage), static f => f.Subject == "scope.json original.approval");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_malformed_scope_json_fails_PKT_SCP_003_and_leaves_both_scope_rules_unchecked()
    {
        var checks = await Run("{");

        Assert.Contains(Failures(checks, ScopingRules.WellFormed), static f => f.Subject == "file scope.json");
        _ = Only(checks, ScopingRules.ScopeSchema, CheckState.Unchecked);
        _ = Only(checks, ScopingRules.ScopeLineage, CheckState.Unchecked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_packet_from_before_scope_json_keeps_its_rules_and_leaves_both_scope_rules_unchecked()
    {
        var checks = await Run(scope: null);

        _ = Only(checks, ScopingRules.ScopeSchema, CheckState.Unchecked);
        _ = Only(checks, ScopingRules.ScopeLineage, CheckState.Unchecked);
        Assert.DoesNotContain(checks, static c => c.State == CheckState.Fail);
        Assert.DoesNotContain(checks, static c => c.Subject == "entry scope.json");
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Scope_json_is_hashed_when_present_and_an_old_packet_keeps_its_pinned_hash()
    {
        var source = new InMemoryScopingPacketSource().With("old", A.ScopingPacket().Build()).With("new", A.ScopingPacket().With(Scope, ScopeFixtures.Gold).Build());

        var old = PacketDigest.Compute((await source.Read("old", CancellationToken.None)).Value).Value.Value;
        var withScope = PacketDigest.Compute((await source.Read("new", CancellationToken.None)).Value).Value.Value;

        Assert.Equal("sha256:30732ac6edd7a08fdca800620d5dcd7b5a042f988787dad3ec954329797501e9", old, StringComparer.Ordinal);
        Assert.NotEqual(old, withScope, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_frozen_brief_rewritten_to_match_a_newer_source_fails_verify_even_with_consistent_digests()
    {
        var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var log = new InMemoryFreezeLog();
        var scoping = new InMemoryScopingPacketSource().With("pkt", A.ScopingPacket().With(Scope, ScopeFixtures.Gold).Build());
        var frozen = await new FreezeScopingPacketService(scoping, log, new FakeTimeProvider(now), PacketFiles.Json)
            .Handle(new FreezeScopingPacketRequest("pkt", "example/repo", "notes-1"), CancellationToken.None);
        Assert.True(frozen.Value.Frozen);

        var rewritten = ScopeFixtures.Gold
            .Replace("never lose an edit.", "show a conflict instead of losing an edit.", StringComparison.Ordinal)
            .Replace(ScopeFixtures.OriginalDigest, ScopeFixtures.RewrittenDigest, StringComparison.Ordinal);
        _ = scoping.With("pkt", A.ScopingPacket().With(Scope, rewritten).Build());
        var checks = ScopingChecks.Run((await scoping.Read("pkt", CancellationToken.None)).Value, PacketFiles.Json);
        var verifier = new VerifyPacketService(new PacketHasher(new InMemoryPacketSource(), scoping, new InMemoryLinePacketSource(), PacketFiles.Json), log);
        var verified = await verifier.Handle(new VerifyPacketRequest("scoping", "pkt", frozen.Value.Hash!.Value, Candidate: false, RepoSlug: "example/repo", Instance: "notes-1"), CancellationToken.None);

        Assert.DoesNotContain(checks, static c => c.State == CheckState.Fail);
        Assert.False(verified.Value.Verified);
    }
}
