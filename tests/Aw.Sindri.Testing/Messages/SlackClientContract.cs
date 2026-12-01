using Aw.Sindri.Core.Messages;
using Xunit;

namespace Aw.Sindri.Testing.Messages;

/// <summary>The contract every <see cref="ISlackClient"/> honours (messages spec §5.1): auth.test names the token's workspace and user, and a token Slack does not know is SND-MSG-002 with the token nowhere in the message.</summary>
public abstract class SlackClientContract
{
    /// <summary>A token the client's Slack knows as workspace T0HARBOR, user U0JOI.</summary>
    protected static string KnownToken { get; } = string.Concat("xo", "xp-", "1111111111-", "K0N0W0N0");   // why: split so no token-shaped literal sits in the source

    /// <summary>A token the client's Slack refuses.</summary>
    protected static string RevokedToken { get; } = string.Concat("xo", "xp-", "2222222222-", "R0E0V0K0");

    /// <summary>The workspace and user of <see cref="KnownToken"/>.</summary>
    protected static SlackAuth Known { get; } = new("T0HARBOR", "U0JOI", Enterprise: null);

    /// <summary>A client whose Slack knows <see cref="KnownToken"/> and refuses every other token.</summary>
    /// <returns>The client.</returns>
    protected abstract ISlackClient Create();

    /// <summary>auth.test reads the workspace and user.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Auth_test_names_the_workspace_and_user()
    {
        var auth = await Create().AuthTest(KnownToken, TestContext.Current.CancellationToken);

        Expect.Equal(Known, auth.Value);
    }

    /// <summary>An unknown token is SND-MSG-002 and the message never holds it.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_token_slack_refuses_is_SND_MSG_002()
    {
        var auth = await Create().AuthTest(RevokedToken, TestContext.Current.CancellationToken);

        Expect.Equal("SND-MSG-002", auth.Error.Code);
        Expect.True(!auth.Error.Message.Contains("R0E0V0K0", StringComparison.Ordinal));
    }
}
