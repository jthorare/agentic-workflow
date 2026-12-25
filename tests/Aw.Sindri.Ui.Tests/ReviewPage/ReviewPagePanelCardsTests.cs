using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>Issue 2793: empty sections leave the card list and collapse into one muted line without repeating strip items, fold/accessibility state updates, and duplicate claims stay hidden.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPagePanelCardsTests
{
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Empty_panels_leave_card_panels_and_collapse_into_one_muted_line_without_repeating_strip_parts()
    {
        _f.Serve("empty-panels");

        var page = await _f.Opened(Token);

        Assert.Empty(page.CardPanels);
        Assert.False(page.HasCardPanels);
        Assert.Equal("Not on this PR: test plan, CI, evidence, risk, conversation", page.EmptyPanelsText);
        Assert.All(page.Strip, static s => Assert.False(s.CanJump));
    }

    [Fact]
    public async Task Mixed_panels_keep_cards_only_for_sections_with_content_and_list_the_remaining_empty_ones_once()
    {
        var page = await _f.Opened("full", ReviewPageFixture.ApplyFixtureMix, Token);

        Assert.Equal(["ci", "risk"], page.CardPanels.Select(static p => p.Id), StringComparer.Ordinal);
        Assert.True(page.HasCardPanels);
        Assert.Equal("Not on this PR: test plan, evidence, conversation", page.EmptyPanelsText);
        Assert.Equal([false, false, true, true], page.Strip.Select(static s => s.CanJump));
    }

    [Fact]
    public async Task Empty_panels_not_in_the_strip_are_all_named_in_the_one_line()
    {
        var page = await _f.Opened("empty-panels", static json => json["strip"] = new JsonArray(), Token);

        Assert.Empty(page.CardPanels);
        Assert.Equal("Not on this PR: required checks, design doc, test plan, CI, evidence, risk, conversation", page.EmptyPanelsText);
    }

    [Fact]
    public async Task Empty_panels_carrying_session_visibility_notices_stay_as_cards_and_stay_jumpable()
    {
        var page = await _f.Opened("empty-panels", static json =>
        {
            foreach (var node in json["panels"]!.AsArray()) // why: the golden holds a panels array
            {
                if (node is JsonObject panel && panel["id"]?.GetValue<string>() is { } id && (string.Equals(id, "docMap", StringComparison.Ordinal) || string.Equals(id, "testPlan", StringComparison.Ordinal)))
                {
                    panel["text"] = "1 doc not visible to this session";
                }
            }
        }, Token);

        Assert.Equal(["docMap", "testPlan"], page.CardPanels.Select(static p => p.Id), StringComparer.Ordinal);
        Assert.True(page.HasCardPanels);
        Assert.Equal("Not on this PR: CI, evidence, risk, conversation", page.EmptyPanelsText);
        Assert.True(page.Strip.Single(static s => string.Equals(s.Panel, "docMap", StringComparison.Ordinal)).CanJump);
        Assert.False(page.Strip.Single(static s => string.Equals(s.Panel, "requiredChecks", StringComparison.Ordinal)).CanJump);
    }

    [Fact]
    public async Task Ready_and_error_panels_stay_cards_with_no_empty_line()
    {
        var full = await _f.Opened(Token);
        _f.Serve("panel-errors");
        var errors = await _f.Opened(Token);

        Assert.Equal(7, full.CardPanels.Count);
        Assert.Equal(string.Empty, full.EmptyPanelsText);
        Assert.Equal(7, errors.CardPanels.Count);
        Assert.Equal(string.Empty, errors.EmptyPanelsText);
    }

    [Fact]
    public async Task Panel_headers_expose_fold_glyph_and_expanded_or_collapsed_accessible_name()
    {
        var page = await _f.Opened(Token, wide: false);
        var checks = page.CardPanels.Single(static p => string.Equals(p.Id, "requiredChecks", StringComparison.Ordinal));
        var risk = page.CardPanels.Single(static p => string.Equals(p.Id, "risk", StringComparison.Ordinal));

        Assert.Equal(("▾", "Required checks, expanded"), (checks.FoldGlyph, checks.HeaderName));
        Assert.Equal(("▸", "Risk, collapsed"), (risk.FoldGlyph, risk.HeaderName));

        risk.IsCollapsed = false;

        Assert.Equal(("▾", "Risk, expanded"), (risk.FoldGlyph, risk.HeaderName));
    }

    [Fact]
    public async Task Doc_map_hides_duplicate_claims_when_items_show_and_keeps_claims_when_doc_is_missing()
    {
        var full = await _f.Opened(Token);
        var withoutStrip = await _f.Opened("full", static json => json["strip"] = new JsonArray(), Token);
        var unresolved = await _f.Opened("full", static json =>
        {
            var docMap = json["panels"]!.AsArray().Single(static p => string.Equals((string?)p!["id"], "docMap", StringComparison.Ordinal))!;
            docMap["data"]!["doc"] = null;
        }, Token);

        Assert.False(full.CardPanels.Single(static p => string.Equals(p.Id, "docMap", StringComparison.Ordinal)).ShowsClaimsText);
        Assert.True(withoutStrip.CardPanels.Single(static p => string.Equals(p.Id, "docMap", StringComparison.Ordinal)).ShowsClaimsText);
        Assert.True(unresolved.CardPanels.Single(static p => string.Equals(p.Id, "docMap", StringComparison.Ordinal)).ShowsClaimsText);
    }

    [Fact]
    public async Task Duplicate_claim_suffixes_deduplicate_to_match_the_strip()
    {
        var page = await _f.Opened("full", static json =>
        {
            var docMap = json["panels"]!.AsArray().Single(static p => string.Equals((string?)p!["id"], "docMap", StringComparison.Ordinal))!;
            docMap["data"]!["claims"] = new JsonArray(
                new JsonObject { ["ref"] = "doc-a#Ph5", ["state"] = "resolved", ["error"] = null },
                new JsonObject { ["ref"] = "doc-b#Ph5", ["state"] = "resolved", ["error"] = null });
            json["strip"]!.AsArray().Single(static s => string.Equals((string?)s!["panel"], "docMap", StringComparison.Ordinal))!["text"] = "Covers Ph5";
        }, Token);

        var doc = page.CardPanels.Single(static p => string.Equals(p.Id, "docMap", StringComparison.Ordinal));
        Assert.Equal("Covers Ph5", doc.ClaimsText);
        Assert.False(doc.ShowsClaimsText);
    }

    [Fact]
    public async Task Jumping_to_an_empty_panel_does_not_move_focus_to_a_missing_card()
    {
        _f.Serve("empty-panels");
        var page = await _f.Opened(Token);

        page.Jump("requiredChecks");

        Assert.Equal(ReviewFocus.None, page.Focus);
    }

    [Fact]
    public async Task Return_from_fix_falls_back_to_strip_first_when_a_panel_or_row_panel_becomes_empty()
    {
        var page = await _f.Opened(Token);
        var panelOnly = new ReviewFocus(ReviewFocusRegion.Panel, "requiredChecks");
        page.ReturnFromFix(panelOnly);
        Assert.Equal(panelOnly, page.Focus);

        var mixed = ReviewPageFixture.Golden("full");
        var checks = mixed["panels"]!.AsArray().Single(static p => string.Equals((string?)p!["id"], "requiredChecks", StringComparison.Ordinal))!.AsObject();
        checks["state"] = "empty";
        checks["text"] = "No required checks for this project";
        _f.Serve(mixed);
        await page.Reload(Token);

        page.ReturnFromFix(panelOnly);
        Assert.Equal(new ReviewFocus(ReviewFocusRegion.StripFirst), page.Focus);

        page.ReturnFromFix(new ReviewFocus(ReviewFocusRegion.Panel, "requiredChecks:ci-ui"));
        Assert.Equal(new ReviewFocus(ReviewFocusRegion.StripFirst), page.Focus);
    }

    [Fact]
    public async Task Opening_another_PR_and_reloading_into_failure_after_empty_panels_reset_cards_and_empty_line()
    {
        _f.Serve("empty-panels");
        var page = await _f.Opened(Token);
        Assert.NotEmpty(page.EmptyPanelsText);

        _f.Server.ReviewPageGate = new TaskCompletionSource();
        var open = page.Open(ReviewPageFixture.Url, "acme/web", 9, Token);
        Assert.Equal((7, true, string.Empty), (page.CardPanels.Count, page.HasCardPanels, page.EmptyPanelsText));
        _f.Server.ReviewPageGate.SetResult();
        await open;
        Assert.NotEmpty(page.EmptyPanelsText);

        _f.Refuse("not-found");
        await page.Reload(Token);
        Assert.Equal((0, false, string.Empty), (page.CardPanels.Count, page.HasCardPanels, page.EmptyPanelsText));
    }
}
