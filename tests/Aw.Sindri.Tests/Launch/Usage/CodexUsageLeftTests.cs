using Aw.Kernel.Testing;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Tests.Launch.Usage;

/// <summary>What is left of Codex, over fixture rollouts (never the real ~/.codex).</summary>
[Lane(TestLane.Unit)]
public sealed class CodexUsageLeftTests : IDisposable
{
    private const string Older = "2026/10/19/rollout-2026-10-19T08-00-00-a.jsonl";
    private const string Newer = "2026/10/19/rollout-2026-10-19T09-00-00-b.jsonl";
    private const string NoFigure = """{"timestamp":"2026-10-19T11:55:00.000Z","payload":{"type":"token_count","rate_limits":null}}""";
    private const string Damaged = """{"timestamp":"2026-10-19T11:55:00.000Z","payload":{"rate_limits":{"primary":{"used_percent":"lots"}}}}""";
    private static readonly DateTimeOffset _now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private readonly UsageFixture _files = new();

    public void Dispose() => _files.Dispose();

    private static string Limits(string at, double used, DateTimeOffset? resets = null)
    {
        var reset = (resets ?? _now.AddHours(1)).ToUnixTimeSeconds();
        var window = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"used_percent\":{used},\"window_minutes\":300,\"resets_at\":{reset}");
        return $$"""{"timestamp":"{{at}}","type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{ {{window}} } } } }""";
    }

    private ProviderUsageLimit Read() => new CodexUsageLeft(_files.Root, new FakeTimeProvider(_now)).Read();

    [Fact]
    public void A_figure_is_read_with_the_time_Codex_reported_it()
    {
        _files.Write(Older, Limits("2026-10-19T08:00:00.000Z", 30), Limits("2026-10-19T11:50:00.000Z", 41));

        var limit = Read();

        Assert.Equal(("codex", UsageLimitState.Ok, new DateTimeOffset(2026, 10, 19, 11, 50, 0, TimeSpan.Zero)), (limit.Provider, limit.State, limit.ObservedAt));
        Assert.Equal([new UsageWindow("5h", 41, _now.AddHours(1))], limit.Windows);
    }

    [Fact]
    public void The_newest_figure_wins_over_the_newest_file_name()
    {
        _files.Write(Older, Limits("2026-10-19T11:50:00.000Z", 41));
        _files.Write(Newer, Limits("2026-10-19T09:00:00.000Z", 12));

        Assert.Equal(41d, Assert.Single(Read().Windows).UsedPct);
    }

    [Theory]
    [InlineData(NoFigure)]
    [InlineData(Damaged)]
    public void A_newer_rollout_with_no_usable_figure_leaves_the_older_ones_figure(string newer)
    {
        _files.Write(Older, Limits("2026-10-19T08:00:00.000Z", 41));
        _files.Write(Newer, newer);

        var limit = Read();

        Assert.Equal((UsageLimitState.Ok, (double?)41), (limit.State, Assert.Single(limit.Windows).UsedPct));
    }

    [Fact]
    public void A_damaged_line_after_a_good_one_in_the_same_rollout_leaves_the_good_figure()
    {
        _files.Write(Older, Limits("2026-10-19T08:00:00.000Z", 41), Damaged);

        var limit = Read();

        Assert.Equal((UsageLimitState.Ok, (double?)41), (limit.State, Assert.Single(limit.Windows).UsedPct));
    }

    [Fact]
    public void A_window_that_has_started_over_has_no_share_used()
    {
        _files.Write(Older, Limits("2026-10-19T08:00:00.000Z", 97, _now.AddHours(-1)));

        Assert.Equal([new UsageWindow("5h", UsedPct: null, _now.AddHours(-1))], Read().Windows);
    }

    [Fact]
    public void A_figure_on_a_line_with_no_time_is_still_a_figure()
    {
        _files.Write(Older, """{"payload":{"rate_limits":{"primary":{"used_percent":4,"window_minutes":300}}}}""");

        var limit = Read();

        Assert.Equal((UsageLimitState.Ok, (DateTimeOffset?)null, (double?)4), (limit.State, limit.ObservedAt, Assert.Single(limit.Windows).UsedPct));
    }

    [Fact]
    public void No_sessions_folder_is_missing_not_zero_percent()
    {
        var limit = new CodexUsageLeft(Path.Combine(_files.Root, "none"), new FakeTimeProvider(_now)).Read();

        Assert.Equal((UsageLimitState.Missing, (DateTimeOffset?)null), (limit.State, limit.ObservedAt));
        Assert.Empty(limit.Windows);
    }

    [Fact]
    public void Sessions_that_never_got_a_figure_are_missing()
    {
        _files.Write(Older, NoFigure);

        Assert.Equal(UsageLimitState.Missing, Read().State);
    }

    [Fact]
    public void A_figure_that_cant_be_read_is_unreadable_not_zero_percent()
    {
        _files.Write(Older, Damaged);

        var limit = Read();

        Assert.Equal(UsageLimitState.Unreadable, limit.State);
        Assert.Empty(limit.Windows);
    }
}
