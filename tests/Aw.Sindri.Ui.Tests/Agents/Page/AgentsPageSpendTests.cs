using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The Agents page's context %, tokens, cost and header totals (#3025): shown only when served, 'price unknown' for unpriced models (never $0), absent when unknown.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsPageSpendTests
{
    private const string Claude = "claude-code/";
    private const string Codex = "codex/";
    private const string Cursor = "cursor/";

    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SessionRowViewModel Row(AgentsPageViewModel page, string prefix) =>
        page.Groups.SelectMany(g => g.Rows).Single(r => r.Ref.StartsWith(prefix, StringComparison.Ordinal));

    [Fact]
    public async Task Row_shows_context_when_served_tokens_and_usd_or_price_unknown_and_omits_unknown_3025()
    {
        var list = AgentsPageFixture.Edited(l =>
        {
            AgentsPageFixture.Row(l, Claude)["spend"] = new JsonObject { ["usd"] = 0.45m, ["tokens"] = 120_000, ["basis"] = "price-table", ["contextPercent"] = 42 };
            AgentsPageFixture.Row(l, Codex)["spend"] = new JsonObject { ["usd"] = 0m, ["tokens"] = 85_000, ["basis"] = "tokens-only" };
        });
        _f.Serve(list);

        var page = await _f.Shown(Token);
        page.Resize(1280);

        Assert.True(page.ShowsSpend);
        Assert.Equal("42% · 120k · $0.45", Row(page, Claude).SpendText);
        Assert.Equal("85k · price unknown", Row(page, Codex).SpendText);
        Assert.DoesNotContain("$0", Row(page, Codex).SpendText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Row(page, Cursor).SpendText);
    }

    [Fact]
    public async Task Usage_column_and_header_spend_stay_hidden_when_no_spend_is_served_3025()
    {
        var page = await _f.Shown(Token);
        page.Resize(1280);

        Assert.False(page.ShowsSpend);
        Assert.False(page.HasSpendHead);
        Assert.Equal(string.Empty, page.SpendHead);
    }

    [Fact]
    public async Task Header_shows_live_and_today_totals_and_never_shows_zero_dollars_for_unpriced_3025()
    {
        var list = AgentsPageFixture.Edited(l =>
        {
            l["spend"] = new JsonObject
            {
                ["live"] = new JsonObject { ["usd"] = 0.45m, ["tokens"] = 120_000, ["basis"] = "price-table" },
                ["today"] = new JsonObject { ["usd"] = 4.20m, ["tokens"] = 3_100_000, ["basis"] = "price-table" },
            };
        });
        _f.Serve(list);
        var page = await _f.Shown(Token);

        Assert.True(page.HasSpendHead);
        Assert.Equal("Live 120k · $0.45 · Today 3.1M · $4.20", page.SpendHead);

        list["spend"] = new JsonObject
        {
            ["today"] = new JsonObject { ["usd"] = 0m, ["tokens"] = 900_000, ["basis"] = "tokens-only" },
        };
        _f.Serve(list);
        await page.Refresh(AgentsPageFixture.Url, Token);

        Assert.Equal("Today 900k · price unknown", page.SpendHead);
        Assert.DoesNotContain("$0", page.SpendHead, StringComparison.Ordinal);
    }
}
