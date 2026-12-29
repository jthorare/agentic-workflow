using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>A limited row says when it resets, in this computer's zone (issue 5962).</summary>
[Trait("Lane", "unit")]
public sealed class HomeResetLineTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("desk", TimeSpan.FromHours(2), "desk", "desk");

    [Theory]
    [InlineData("2026-01-01T18:00:00Z", "Resets today at 20:00")]
    [InlineData("2026-01-02T23:00:00Z", "Resets Jan 3 at 01:00")]
    [InlineData("2026-01-01T00:50:00Z", "Reset at 02:50. Not resumed yet.")]
    [InlineData("2025-12-31T18:00:00Z", "Reset Dec 31 at 20:00. Not resumed yet.")]
    public void The_sub_line_is_the_reset_in_the_local_zone(string resetsAt, string said)
    {
        var row = new HomeRowView("lane:limited:api", 1, "agent-limited", "needs-you", "api: stopped at its weekly limit", [], "you", _now, new HomeRankView(0, 1, 1, 1), [], [], "open", SnoozeUntil: null, DoneAt: null, [], new HomeSourceView("home-lanes", _now, Connection: null))
        {
            ResetsAt = DateTimeOffset.Parse(resetsAt, System.Globalization.CultureInfo.InvariantCulture),
        };

        Assert.Equal(said, HomeRowItem.Of(row, _now, _zone).SubLine);
    }
}
