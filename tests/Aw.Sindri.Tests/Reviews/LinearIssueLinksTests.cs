using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The Linear issue keys a PR page links to: the title, the body and the branch (#5525 R2).</summary>
[Lane(TestLane.Unit)]
public sealed class LinearIssueLinksTests
{
    private static readonly string[] _teams = ["ENG", "OPS"];

    [Fact]
    public void A_key_of_a_listed_team_in_the_title_is_found()
    {
        Assert.Equal(["ENG-12"], LinearIssueLinks.Find("ENG-12: add retry budget", body: null, branch: null, _teams));
    }

    [Fact]
    public void A_key_of_an_unlisted_team_is_left_out_so_SHA_256_is_not_an_issue()
    {
        Assert.Empty(LinearIssueLinks.Find("Use SHA-256 for the digest", "UTF-8 everywhere", "fix/utf-8-names", _teams));
    }

    [Fact]
    public void A_linear_url_in_the_body_links_its_key_whatever_the_team()
    {
        Assert.Equal(["WEB-9"], LinearIssueLinks.Find("Fix", "See https://linear.app/acme/issue/web-9/fix-the-thing for the report", branch: null, _teams));
    }

    [Fact]
    public void A_branch_named_the_way_linear_names_it_is_found_in_upper_case()
    {
        Assert.Equal(["ENG-123"], LinearIssueLinks.Find("Fix", body: null, "joi/eng-123-fix-retry", _teams));
    }

    [Fact]
    public void Each_key_shows_once_in_the_order_it_was_found()
    {
        Assert.Equal(["OPS-4", "ENG-12"], LinearIssueLinks.Find("OPS-4 and ENG-12", "ENG-12 again, OPS-4 too", "eng-12-x", _teams));
    }

    [Fact]
    public void No_teams_means_only_urls_link()
    {
        Assert.Equal(["ENG-5"], LinearIssueLinks.Find("ENG-12 title", "https://linear.app/acme/issue/ENG-5", "eng-12-x", teams: []));
    }
}
