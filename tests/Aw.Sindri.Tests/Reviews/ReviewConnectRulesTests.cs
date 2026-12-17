using Aw.Connectors.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Reviews;

public sealed class ReviewConnectRulesTests
{
    private static readonly GitHubAccount _missing = new(GitHubAccountState.Missing, Connection: null, Login: null);
    private static readonly GitHubAccount _connected = new(GitHubAccountState.Connected, Connection: "con_github", Login: "joi-example");

    /// <summary>#5068: a GitHub 401 reaches the rules as AW-CONNECTORS-002; a connected account GitHub refused asks for sign-in again.</summary>
    [Fact, Trait("Lane", "unit")]
    public void A_connection_whose_token_github_rejected_shows_sign_in_again()
    {
        var connect = ReviewConnectRules.For(_connected, profileHasToken: false, lastCode: ConnectorsErrors.Unauthorized.Code);

        Assert.NotNull(connect);
        Assert.Equal(("SND-REVIEW-009", "sign-in-again", "Sign in to GitHub again", "con_github"), (connect.Code, connect.Action, connect.Text, connect.Connection));
    }

    /// <summary>#5068: a GitHub 5xx reaches the rules as AW-CONNECTORS-006; the token is fine, so signing in again fixes nothing.</summary>
    [Fact, Trait("Lane", "unit")]
    public void A_connection_github_answered_badly_shows_no_action()
        => Assert.Null(ReviewConnectRules.For(_connected, profileHasToken: false, lastCode: ConnectorsErrors.BadReply.Code));

    [Fact, Trait("Lane", "unit")]
    public void No_connection_and_a_profile_token_github_rejected_shows_connect_github()
    {
        var connect = ReviewConnectRules.For(_missing, profileHasToken: true, lastCode: ConnectorsErrors.Unauthorized.Code);

        Assert.NotNull(connect);
        Assert.Equal(("SND-REVIEW-008", "connect", "Connect GitHub", null), (connect.Code, connect.Action, connect.Text, connect.Connection));
    }

    [Fact, Trait("Lane", "unit")]
    public void No_connection_and_a_profile_token_github_answered_badly_shows_no_action()
        => Assert.Null(ReviewConnectRules.For(_missing, profileHasToken: true, lastCode: ConnectorsErrors.BadReply.Code));

    [Fact, Trait("Lane", "unit")]
    public void No_connection_and_a_profile_token_github_refused_shows_connect_github()
    {
        var connect = ReviewConnectRules.For(_missing, profileHasToken: true, lastCode: "AW-CONNECTORS-007");

        Assert.NotNull(connect);
        Assert.Equal("SND-REVIEW-008", connect.Code);
        Assert.Equal("Connect GitHub", connect.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public void No_connection_and_a_working_profile_token_shows_no_action()
        => Assert.Null(ReviewConnectRules.For(_missing, profileHasToken: true, lastCode: null));

    [Fact, Trait("Lane", "unit")]
    public void No_connection_and_no_profile_token_shows_connect_github()
        => Assert.Equal("SND-REVIEW-008", ReviewConnectRules.For(_missing, profileHasToken: false, lastCode: null)?.Code);
}
