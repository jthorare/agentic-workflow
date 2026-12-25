using Aw.Connectors.Core;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The words of the Reviews list's error lines: product words, the code kept apart for a tooltip (#2791 item 4).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewFreshnessWordsTests
{
    private static readonly DateTimeOffset _day = new(2026, 11, 11, 7, 59, 0, TimeSpan.Zero);

    [Fact]
    public void A_failing_source_says_github_didnt_answer_and_keeps_the_code_apart()
    {
        var stale = ReviewFreshness.Stale(new ProjectSourceFreshness("github", Usable: true, _day, ConnectorsErrors.BadReply.Code));

        Assert.Equal(("PR list is from 07:59. GitHub didn't answer.", ConnectorsErrors.BadReply.Code), (stale?.Text, stale?.Code));
    }

    [Fact]
    public void A_source_that_failed_before_its_first_read_says_the_list_was_never_read()
    {
        var stale = ReviewFreshness.Stale(new ProjectSourceFreshness("github", Usable: false, LastSync: null, ConnectorsErrors.BadReply.Code));

        Assert.Equal("PR list was never read. GitHub didn't answer.", stale?.Text);
    }

    [Fact]
    public void A_refused_token_says_to_reconnect_github()
    {
        var stale = ReviewFreshness.Stale(new ProjectSourceFreshness("github", Usable: true, _day, ConnectorsErrors.Unauthorized.Code));

        Assert.Equal("PR list is from 07:59. GitHub didn't accept the sign-in. Reconnect GitHub.", stale?.Text);
    }

    [Fact]
    public void The_freshness_row_of_a_failing_source_names_no_code()
    {
        var row = ReviewFreshness.Row(new ProjectSourceFreshness("github", Usable: true, _day, ConnectorsErrors.BadReply.Code), _day);

        Assert.Equal("not answering", row.Text);
    }
}
