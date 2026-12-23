using Aw.Kernel.Testing;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch.Usage;

/// <summary>What is left of Codex, over fixture rollouts (never the real ~/.codex).</summary>
[Lane(TestLane.Unit)]
public sealed class CodexLimitsTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private readonly UsageFixture _files = new();

    public void Dispose() => _files.Dispose();

    // 1792400400 is 2026-10-19T13:00:00Z, one hour after _now.
    private static string Limits(string at, double used, long resets = 1792400400) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $$$"""{"timestamp":"{{{at}}}","type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":{{{used}}},"window_minutes":300,"resets_at":{{{resets}}}}}}}""");

    private ProviderUsageLimit Read() => new CodexLimits(_files.Root, new FakeTimeProvider(_now)).Read();

    [Fact]
    public void The_newest_rollouts_last_figure_is_read_with_the_time_Codex_reported_it()
    {
        _files.Write("2026/10/18/rollout-2026-10-18T08-00-00-a.jsonl", Limits("2026-10-18T08:00:00.000Z", 90));
        _files.Write("2026/10/19/rollout-2026-10-19T08-00-00-b.jsonl", Limits("2026-10-19T08:00:00.000Z", 30), Limits("2026-10-19T11:50:00.000Z", 41));

        var limit = Read();

        Assert.Equal(("codex", UsageLimitState.Ok, new DateTimeOffset(2026, 10, 19, 11, 50, 0, TimeSpan.Zero)), (limit.Provider, limit.State, limit.ObservedAt));
        var window = Assert.Single(limit.Windows);
        Assert.Equal(("5h", 41d, (DateTimeOffset?)_now.AddHours(1)), (window.Name, window.UsedPct, window.ResetsAt));
    }

    [Fact]
    public void A_newer_rollout_with_no_figure_leaves_the_older_ones_figure()
    {
        _files.Write("2026/10/19/rollout-2026-10-19T08-00-00-a.jsonl", Limits("2026-10-19T08:00:00.000Z", 41));
        _files.Write("2026/10/19/rollout-2026-10-19T09-00-00-b.jsonl", UsageFixture.CodexModel("2026-10-19T09:00:00.000Z", "gpt-5"));

        Assert.Equal(41d, Assert.Single(Read().Windows).UsedPct);
    }

    [Fact]
    public void No_sessions_folder_is_missing_not_zero_percent()
    {
        var limit = new CodexLimits(Path.Combine(_files.Root, "none"), new FakeTimeProvider(_now)).Read();

        Assert.Equal((UsageLimitState.Missing, (DateTimeOffset?)null), (limit.State, limit.ObservedAt));
        Assert.Empty(limit.Windows);
    }

    [Fact]
    public void A_figure_that_cant_be_read_is_unreadable_not_zero_percent()
    {
        _files.Write("2026/10/19/rollout-2026-10-19T08-00-00-a.jsonl", """{"payload":{"rate_limits":{"primary":{"used_percent":"lots"}}}}""");

        var limit = Read();

        Assert.Equal(UsageLimitState.Unreadable, limit.State);
        Assert.Empty(limit.Windows);
    }
}
