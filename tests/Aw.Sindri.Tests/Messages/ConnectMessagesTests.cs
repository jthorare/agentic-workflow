using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.ConnectMessages;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Messages;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>M1d (messages spec §5.1, §10): 'sindri messages connect' takes only a User OAuth Token; a bot, app-level or cookie token is refused by prefix before any call (SND-MSG-030).</summary>
[Lane(TestLane.Unit)]
public sealed class ConnectMessagesTests
{
    // why: every token is split so no token-shaped literal sits in the source
    private static readonly string _token = string.Concat("xo", "xp-", "1234567890-", "A0B1C2D3E4");
    private static readonly string _second = string.Concat("xo", "xp-", "1234567890-", "F5G6H7J8K9");

    private readonly FakeSlackClient _slack = new();
    private readonly InMemoryConnectionStore _store = new();
    private readonly FakeConnectionSecrets _secrets = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    [Theory]
    [InlineData("xo", "xb-")]
    [InlineData("xa", "pp-1-")]
    [InlineData("xo", "xc-")]
    public async Task Wrong_token_prefix_is_refused_before_any_call(string head, string tail)
    {
        var token = head + tail + "0000000000-A0B1C2D3E4";

        var answer = await Connect(token);

        Assert.Equal("SND-MSG-030", answer.Error.Code);
        Assert.DoesNotContain("A0B1C2D3E4", answer.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _slack.Calls);
        Assert.Empty(_store.Rows);
    }

    [Fact]
    public async Task Connect_stores_slack_messages_with_no_preset_and_the_auth_test_ids()
    {
        _ = _slack.Knows(_token, new SlackAuth("T0HARBOR", "U0JOI", Enterprise: null));

        var answer = await Connect(_token);

        Assert.Equal(new ConnectMessagesResponse("slack:messages", "T0HARBOR", "U0JOI", Manifest: null), answer.Value);
        var row = Assert.Single(_store.Rows);
        Assert.Equal(SlackMessagesConnection.Key, row.Name);
        Assert.Null(row.Preset);
        Assert.Equal(ConnectionStatus.Connected, row.Status);
        Assert.Equal("T0HARBOR", row.Config["workspace"]);
        Assert.Equal("U0JOI", row.Config["user"]);
        Assert.Equal("https://slack.com/api/auth.test", row.Config["probeUrl"]);
        // why: the row points at the one entry the token went to
        Assert.Equal(_token, _secrets.Tokens(row.SecretPointer!.ToString())?.AccessToken);
    }

    [Fact]
    public async Task A_reconnect_in_the_same_workspace_replaces_the_token_and_keeps_when_it_was_made()
    {
        _ = _slack.Knows(_token, new SlackAuth("T0HARBOR", "U0JOI", Enterprise: null)).Knows(_second, new SlackAuth("T0HARBOR", "U0JOI", Enterprise: null));
        _ = await Connect(_token);
        _clock.Advance(TimeSpan.FromDays(3));

        var answer = await Connect(_second);

        Assert.True(answer.IsSuccess);
        var row = Assert.Single(_store.Rows);
        Assert.Equal(KnownInstants.Epoch, row.CreatedAt);
        Assert.Equal(KnownInstants.Epoch.AddDays(3), row.UpdatedAt);
        // why: the reconnect stored a pointer
        Assert.Equal(_second, _secrets.Tokens(row.SecretPointer!.ToString())?.AccessToken);
    }

    [Fact]
    public async Task A_token_for_another_workspace_is_SND_MSG_024_and_changes_nothing()
    {
        _ = _slack.Knows(_token, new SlackAuth("T0HARBOR", "U0JOI", Enterprise: null)).Knows(_second, new SlackAuth("T0FERRY", "U0JOI", Enterprise: null));
        _ = await Connect(_token);

        var answer = await Connect(_second);

        Assert.Equal("SND-MSG-024", answer.Error.Code);
        var row = Assert.Single(_store.Rows);
        Assert.Equal("T0HARBOR", row.Config["workspace"]);
        // why: the first connect stored a pointer
        Assert.Equal(_token, _secrets.Tokens(row.SecretPointer!.ToString())?.AccessToken);
    }

    [Theory]
    [InlineData("SND-MSG-002")]
    [InlineData("SND-MSG-019")]
    [InlineData("SND-MSG-005")]
    public async Task An_auth_test_failure_comes_through_and_stores_nothing(string code)
    {
        var failure = SindriErrors.All.Single(e => e.Code == code);
        _ = _slack.Fails(_token, failure.With("from Slack"));

        var answer = await Connect(_token);

        Assert.Equal(code, answer.Error.Code);
        Assert.Empty(_store.Rows);
        Assert.Empty(_secrets.Pointers);
    }

    [Fact]
    public async Task A_secret_store_that_fails_writes_no_row()
    {
        _ = _slack.Knows(_token, new SlackAuth("T0HARBOR", "U0JOI", Enterprise: null));
        _secrets.Fails = true;

        var answer = await Connect(_token);

        Assert.Equal("SND-CONN-006", answer.Error.Code);
        Assert.Empty(_store.Rows);
    }

    [Fact]
    public async Task The_manifest_answer_stores_nothing_and_calls_nobody()
    {
        var answer = await Service().Handle(new ConnectMessagesRequest(Token: null, Manifest: true), TestContext.Current.CancellationToken);

        Assert.Equal(MessagesManifest.Yaml, answer.Value.Manifest);
        Assert.Null(answer.Value.Connection);
        Assert.Equal(0, _slack.Calls);
        Assert.Empty(_store.Rows);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("xoxp")]
    public void Anything_but_a_user_token_is_refused(string? token)
    {
        var checkedToken = SlackUserToken.Check(token);

        Assert.True(checkedToken.IsError);
        Assert.Equal("SND-MSG-030", checkedToken.Error.Code);
    }

    [Fact]
    public void A_user_token_passes_the_prefix_check() => Assert.Equal(_token, SlackUserToken.Check(_token).Value);

    private ValueTask<Result<ConnectMessagesResponse>> Connect(string token) =>
        Service().Handle(new ConnectMessagesRequest(token, Manifest: false), TestContext.Current.CancellationToken);

    private ConnectMessagesService Service() => new(_slack, _store, _secrets, _clock, new FixedCallerContextAccessor(current: null));
}
