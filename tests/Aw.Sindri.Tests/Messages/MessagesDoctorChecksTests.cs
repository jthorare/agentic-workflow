using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Features.GetMessagesStatus;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Connections;

namespace Aw.Sindri.Tests.Messages;

/// <summary>The four 'messages:*' doctor rows (messages spec §8.4, §14 M1f, T1): token, sync, store and model. A box with no Slack connection reads 'not configured' on all four, and no row ever holds a token or message text.</summary>
[Lane(TestLane.Integration)]
public sealed class MessagesDoctorChecksTests : IDisposable
{
    private static readonly string[] _names = ["messages:token", "messages:sync", "messages:store", "messages:model"];

    private readonly ConnectionHarness _h = new();
    private readonly MessagesHome _home;

    public MessagesDoctorChecksTests()
    {
        _home = new MessagesHome(_h.Clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    private async Task<IReadOnlyList<DoctorCheck>> Rows() => await new MessagesDoctorChecks(_h.Store, _home.Store, _h.Ledger, _h.Environment).Run(Cancel);

    private async Task<DoctorCheck> Row(string name) => Assert.Single(await Rows(), c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private async Task Connect(string pointer = "keychain:sindri-connection/slack.messages", ConnectionStatus status = ConnectionStatus.Connected) =>
        Assert.True((await _h.Store.Upsert(ConnectionSamples.Oauth(MessagesName(), status) with
        {
            Preset = null,
            Config = MessagesConnection.Config("T0HARBOR", "U0JOI"),
            SecretPointer = SecretPointer.Parse(pointer).Value,
        }, Cancel)).IsSuccess);

    private static ConnectionName MessagesName() => ConnectionName.Parse(MessagesConnection.Name).Value;

    [Fact]
    public async Task No_connection_gives_four_ok_rows_that_say_not_configured()
    {
        var rows = await Rows();

        Assert.True(_names.SequenceEqual(rows.Select(static r => r.Name), StringComparer.Ordinal));
        Assert.All(rows, static r =>
        {
            Assert.Equal(CheckState.Ok, r.State);
            Assert.StartsWith("not configured (", r.Detail, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_keychain_token_is_ok_and_names_the_keychain_not_the_token()
    {
        await Connect();

        var row = await Row("messages:token");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Contains("keychain", row.Detail, StringComparison.Ordinal);
        Assert.Contains("T0HARBOR", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_token_in_a_file_says_owner_only_file()
    {
        await Connect("file:/home/joi/.sindri/slack-messages");

        var row = await Row("messages:token");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Contains("owner-only file", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connection_that_needs_sign_in_warns_with_the_connect_fix()
    {
        await Connect(status: ConnectionStatus.NeedsSignIn);

        var row = await Row("messages:token");

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("sindri messages connect", row.Fix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SLACK_TOKEN")]
    [InlineData("AW_MESSAGES_TOKEN")]
    public async Task A_leftover_token_variable_warns_by_name_and_never_shows_its_value(string variable)
    {
        await Connect();
        _h.Environment.Set(variable, "xo" + "xp-not-a-real-value");

        var row = await Row("messages:token");

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains(variable, row.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-value", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sync_without_a_poll_says_no_read_yet()
    {
        await Connect();

        var row = await Row("messages:sync");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Contains("no read yet", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sync_names_the_time_of_the_last_poll()
    {
        await Connect();
        await _h.Hold();
        await _h.Events().Polled(new PollCounts(MessagesName(), "slack.message", Count: 3, Started: 0, Skipped: 0), grant: null, Cancel);

        var row = await Row("messages:sync");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Contains(_h.Clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd HH:mm'Z'", CultureInfo.InvariantCulture), row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Store_counts_its_conversations()
    {
        await Connect();
        await _home.Conversation("T0HARBOR", "C0HARBOR", ConversationKind.Channel);

        var row = await Row("messages:store");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Contains("1 conversation", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Model_is_off_while_nothing_turns_it_on_and_names_no_provider()
    {
        await Connect();

        var row = await Row("messages:model");

        Assert.Equal(CheckState.Ok, row.State);
        Assert.StartsWith("off", row.Detail, StringComparison.Ordinal);
    }
}
