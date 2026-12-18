using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Profile;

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
}
