using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.PollConnections;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// PR babysitter reviewer allowlist and `hands_off` guardrails (boards spec PR 6, TP-37):
/// proves comments from GitHub logins outside `boards.babysitter.allowedReviewers` are ignored,
/// `hands_off = true` cards skip automation cleanly, and `boards.babysitter.allowedReviewers` parses cleanly from `profile.yaml`.
/// </summary>
public sealed class PrBabysitterAllowlistAndHandsOffTests
{
    private static readonly BoardCardRow _activeCard = new(
        BoardCardId.From("crd-1"), BoardId.From("brd-1"), "In Review", "Fix retries", "ENG-42", "jthorare/agentic-workflow#99", HandsOff: false, Version: 2, KnownInstants.Epoch);

    private static readonly BoardCardRow _handsOffCard = _activeCard with { HandsOff = true };

    [Fact, Trait("Lane", "unit")]
    public void Comments_from_logins_outside_allowedReviewers_are_ignored_and_allowlisted_logins_pass()
    {
        var settings = new BoardBabysitterSettings(["jthorare", "coderabbitai[bot]"]);

        var unknown = PrBabysitterGuard.Evaluate(_activeCard, "review_comment", "drive-by-user", settings);
        var missingAllowlist = PrBabysitterGuard.Evaluate(_activeCard, "github.pr.comment", "jthorare", settings: null);
        var emptyAllowlist = PrBabysitterGuard.Evaluate(_activeCard, "github.pr.comment", "jthorare", new BoardBabysitterSettings([]));
        var allowed = PrBabysitterGuard.Evaluate(_activeCard, "review_comment", "JTHORARE", settings);
        var allowedBot = PrBabysitterGuard.Evaluate(_activeCard, "github.pr.comment", "coderabbitai[bot]", settings);

        Assert.Equal((false, SindriErrors.BabysitterReviewerNotAllowed.Code), (unknown.Allowed, unknown.Code));
        Assert.Equal((false, SindriErrors.BabysitterReviewerNotAllowed.Code), (missingAllowlist.Allowed, missingAllowlist.Code));
        Assert.Equal((false, SindriErrors.BabysitterReviewerNotAllowed.Code), (emptyAllowlist.Allowed, emptyAllowlist.Code));
        Assert.True(allowed.Allowed);
        Assert.True(allowedBot.Allowed);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("ci_failed", null)]
    [InlineData("review_comment", "jthorare")]
    [InlineData("merge_conflict", null)]
    public void Hands_off_cards_skip_all_babysitter_automation_cleanly(string eventKind, string? reviewer)
    {
        var settings = new BoardBabysitterSettings(["jthorare"]);

        var decision = PrBabysitterGuard.Evaluate(_handsOffCard, eventKind, reviewer, settings);

        Assert.False(decision.Allowed);
        Assert.Equal(SindriErrors.CardHandsOff.Code, decision.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Profile_parses_boards_babysitter_allowedReviewers_and_keeps_hash_when_boards_is_omitted()
    {
        var yaml = string.Join(
            '\n',
            "schemaVersion: 1",
            "user: thor",
            "boards:",
            "  prSync:",
            "    filter: mine",
            "    staleHours: 12",
            "  babysitter:",
            "    allowedReviewers:",
            "      - jthorare",
            "      - reviewer-bot");

        var problem = YamlToJson.TryConvert(yaml, out var json);
        Assert.Null(problem);
        var parsed = AwJson.Deserialize<SindriProfile>(json, AwJson.CreateOptions(Host.SindriJsonContext.Default));
        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.ToString() : null);
        Assert.Equal(["jthorare", "reviewer-bot"], parsed.Value.Boards?.Babysitter?.AllowedReviewers);
        Assert.Equal(12, parsed.Value.Boards?.PrSync?.StaleHours);

        var bare = new SindriProfile(1, "thor");
        var withNullBoards = new SindriProfile(1, "thor", Boards: null);
        Assert.Equal(
            ProfileHashing.Of(AwJson.Serialize(bare, AwJson.CreateOptions(Host.SindriJsonContext.Default))),
            ProfileHashing.Of(AwJson.Serialize(withNullBoards, AwJson.CreateOptions(Host.SindriJsonContext.Default))));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Poll_round_production_gate_enforces_allowedReviewers_and_hands_off_before_starting_runs()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = new PollWorld();
        await world.Connect();
        var grant = world.Connections.Held.Current!;
        var cards = await BoardCardsHarness.Start();
        var c99 = (await cards.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("pr-99"), "Active PR"), ct)).Value.Card;
        _ = (await cards.Cards().Link(new BoardCardLinking(c99.Id, BoardCardLinkKind.Pr, "jthorare/agentic-workflow#99", Primary: true), ct)).Value;
        var c100 = (await cards.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("pr-100"), "Hands-off PR"), ct)).Value.Card;
        var c100Linked = (await cards.Cards().Link(new BoardCardLinking(c100.Id, BoardCardLinkKind.Pr, "jthorare/agentic-workflow#100", Primary: true), ct)).Value.Card;
        _ = (await cards.Cards().SetHandsOff(new BoardCardFlagging(c100Linked.Id, HandsOff: true, c100Linked.Version), ct)).Value;
        await cards.Boards.CatchUp();

        var profile = new SindriProfile(1, "thor", Boards: new BoardSettings(Babysitter: new BoardBabysitterSettings(["jthorare"])));
        var approved = new FixedApprovedProfile(new LoadedProfile(profile, ProfileHash.From(new string('a', 64)), "test"));
        var gate = new PollBabysitterGate(approved, cards.Boards.Views.Views);

        var conn = ConnectionName.Parse("github:work").Value;
        var kind = new EventKind("github.pr.comment");
        var trigger = new PollTrigger(WorkflowId.From("WF-00000000000000000000000000000077"), WorkflowSlug.From("pr-babysitter-reviews"), 1, Filter: null, Concurrency: GraphConcurrency.Queue);
        var poller = new ScriptedPoller(PollWorld.Page("c1", Comment(kind, "d-denied", "99", "drive-by-user"), Comment(kind, "d-handsoff", "100", "jthorare"), Comment(kind, "d-allowed", "99", "jthorare")));

        var outcome = await world.Round().Run(new RoundRequest(new PollGroup(conn, kind, [trigger]), ConnectionSamples.Oauth(conn), poller, Cursor: null, gate), grant, ct);

        Assert.True(outcome.IsSuccess, outcome.IsError ? outcome.Error.ToString() : null);
        Assert.Equal((1, 2), (outcome.Value.Started, outcome.Value.Skipped));
        Assert.Contains("d-allowed", Assert.Single(world.Starter.Requests).Trigger, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_removed_card_with_red_CI_starts_no_agent()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = new PollWorld();
        await world.Connect();
        var grant = world.Connections.Held.Current!;
        var cards = await BoardCardsHarness.Start();
        var card = (await cards.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("pr-101"), "Removed PR"), ct)).Value.Card;
        var linked = (await cards.Cards().Link(new BoardCardLinking(card.Id, BoardCardLinkKind.Pr, "jthorare/agentic-workflow#101", Primary: true), ct)).Value.Card;
        _ = (await cards.Cards().SetRemoved(new BoardCardArchiving(linked.Id, Archived: true, linked.Version), ct)).Value;
        await cards.Boards.CatchUp();

        var profile = new SindriProfile(1, "thor", Boards: new BoardSettings(Babysitter: new BoardBabysitterSettings(["jthorare"])));
        var gate = new PollBabysitterGate(new FixedApprovedProfile(new LoadedProfile(profile, ProfileHash.From(new string('a', 64)), "test")), cards.Boards.Views.Views);
        var conn = ConnectionName.Parse("github:work").Value;
        var kind = new EventKind("github.pr.checks");
        var trigger = new PollTrigger(WorkflowId.From("WF-00000000000000000000000000000078"), WorkflowSlug.From("pr-babysitter-checks"), 1, Filter: null, Concurrency: GraphConcurrency.Queue);
        var poller = new ScriptedPoller(PollWorld.Page("c1", Comment(kind, "d-red", "101", "jthorare")));

        var outcome = await world.Round().Run(new RoundRequest(new PollGroup(conn, kind, [trigger]), ConnectionSamples.Oauth(conn), poller, Cursor: null, gate), grant, ct);

        Assert.True(outcome.IsSuccess, outcome.IsError ? outcome.Error.ToString() : null);
        Assert.Equal((0, 1), (outcome.Value.Started, outcome.Value.Skipped));
        Assert.Empty(world.Starter.Requests);
    }

    private static PolledEvent Comment(EventKind kind, string delivery, string prNum, string commenter) => new(
        delivery, kind, KnownInstants.Epoch,
        new Dictionary<string, string>(StringComparer.Ordinal) { ["repo"] = "jthorare/agentic-workflow", ["number"] = prNum, ["commenter"] = commenter, ["author"] = "author-x" });

    private sealed class FixedApprovedProfile(LoadedProfile? profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(profile));
    }

    private sealed class ScriptedPoller(Result<PollResult> page) : IEventPoller
    {
        public string Preset => "github";

        public ValueTask<Result<PollResult>> Poll(Connection connection, EventKind kind, string? cursor, CancellationToken cancellationToken) => ValueTask.FromResult(page);
    }
}
