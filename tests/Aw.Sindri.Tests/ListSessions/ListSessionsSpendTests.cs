using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>GET /sessions per-session spend and header totals (#3025): only from facts Sindri collects, unpriced models marked 'tokens-only', unknown values null and never guessed.</summary>
[Lane(TestLane.Unit)]
public sealed class ListSessionsSpendTests
{
    private readonly SessionsRig _r = new();

    private ListSessionsService Service() => new(_r.Snapshot, _r.Catalog, _r.Base.Profiles, _r.Base.Callers, _r.Base.Clock, _r.Facts(), new ListSessionsBoardScope(new ViewsHarness().Views));

    private async Task<SessionList> List() => (await Service().Handle(new ListSessionsRequest(), SessionsRig.Token)).Value;

    [Fact]
    public async Task ListSessions_attaches_priced_and_unpriced_spend_per_live_session_and_leaves_unknown_null()
    {
        // claude-sonnet-4: $3/M input, $15/M output -> 100k input ($0.30) + 10k output ($0.15) = $0.45, 110k tokens
        _r.Usage.Set("claude-code", SessionsRig.ClaudeId, new ModelTokens("claude-sonnet-4-20260101", Input: 100_000, CacheRead: 0, CacheWrite: 0, Output: 10_000));
        _r.Usage.Set("codex", SessionsRig.CodexId, new ModelTokens("unpriced-local-model", Input: 50_000, CacheRead: 0, CacheWrite: 0, Output: 5_000));
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var list = await List();

        var claude = list.Sessions[0].Spend;
        var codex = list.Sessions[1].Spend;
        Assert.NotNull(claude);
        Assert.Equal((0.45m, 110_000L, "price-table", (int?)null), (claude.Usd, claude.Tokens, claude.Basis, claude.ContextPercent));
        Assert.NotNull(codex);
        Assert.Equal((0m, 55_000L, "tokens-only", (int?)null), (codex.Usd, codex.Tokens, codex.Basis, codex.ContextPercent));
        Assert.Null(list.Sessions[2].Spend);   // cursor has IdKnown = false, so spend is absent, never guessed
        Assert.NotNull(list.Spend?.Live);
        Assert.Equal((0.45m, 165_000L, "tokens-only"), (list.Spend.Live.Usd, list.Spend.Live.Tokens, list.Spend.Live.Basis));
        Assert.Null(list.Spend.Today);
    }

    [Fact]
    public async Task ListSessions_sums_today_spend_across_landed_agents_without_blocking()
    {
        _r.Spend.Set("claude-code", new AgentSpend(2.50m, 1_200_000, SpendBasis.PriceTable), landed: true);
        _r.Spend.Set("codex", new AgentSpend(0.75m, 400_000, SpendBasis.PriceTable), landed: true);
        _r.Spend.Set("cursor", spend: null, landed: false);
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var list = await List();

        Assert.NotNull(list.Spend?.Today);
        Assert.Equal((3.25m, 1_600_000L, "price-table"), (list.Spend.Today.Usd, list.Spend.Today.Tokens, list.Spend.Today.Basis));
        Assert.Null(list.Spend.Live);
    }

    [Fact]
    public async Task ListSessions_leaves_list_Spend_null_when_no_usage_is_collected()
    {
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var list = await List();

        Assert.Null(list.Spend);
        Assert.All(list.Sessions, s => Assert.Null(s.Spend));
    }
}
