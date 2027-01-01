using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewChat;

/// <summary>The chat goes along to the next pull request (issue 2980), and the next message names the new one.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewChatAlongTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7474");
    private readonly FakeSindriApi _fake = new();
    private readonly FakeTerminalConnector _terminal = new() { StaysOpen = true };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_same_agent_goes_along_and_its_next_message_names_the_new_pull_request()
    {
        var chat = await Started();

        chat.CarryToNext("acme/demo#8");
        Bind(chat, 8);

        Assert.Equal(ReviewChatState.Live, chat.State);
        Assert.Contains("came along from acme/demo#7", chat.AlongText, StringComparison.Ordinal);
        Assert.DoesNotContain(_terminal.Sent, static m => m.Contains("We are now on", StringComparison.Ordinal));

        await Send(chat, "is this safe?");

        Assert.Contains(_terminal.Sent, static m => m.Contains("We are now on pull request acme/demo#8", StringComparison.Ordinal));
        Assert.False(chat.CameAlong);
        _ = Assert.Single(_fake.Starts);
    }

    [Fact]
    public async Task Opening_another_pull_request_any_other_way_gets_its_own_chat()
    {
        var chat = await Started();

        Bind(chat, 8);

        Assert.Equal((ReviewChatState.Idle, false), (chat.State, chat.CameAlong));
    }

    [Fact]
    public async Task A_pending_carry_is_dropped_when_another_pull_request_is_opened_first()
    {
        var chat = await Started();
        chat.CarryToNext("acme/demo#8");

        Bind(chat, 20);
        Assert.Equal((ReviewChatState.Idle, false), (chat.State, chat.CameAlong));

        Bind(chat, 8);
        Assert.Equal((ReviewChatState.Idle, false), (chat.State, chat.CameAlong));
    }

    [Fact]
    public async Task A_new_chat_instead_leaves_the_old_one_where_it_was()
    {
        var chat = await Started();
        chat.CarryToNext("acme/demo#8");
        Bind(chat, 8);

        chat.LeaveBehind();

        Assert.Equal((ReviewChatState.Idle, false), (chat.State, chat.CameAlong));
        Bind(chat, 7);
        Assert.Equal((ReviewChatState.Live, false), (chat.State, chat.CameAlong));
    }

    private static void Bind(ReviewChatViewModel chat, int number) =>
        chat.Bind(_api, "acme/demo", number, "https://github.com/acme/demo/pull/" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), "Title");

    private async Task<ReviewChatViewModel> Started()
    {
        var chat = new ReviewChatViewModel(_fake, new Preferences(new InMemoryPreferencesStore()), _terminal, () => "act0123456789abc");
        Bind(chat, 7);
        await chat.Start(Token);
        return chat;
    }

    private async Task Send(ReviewChatViewModel chat, string text)
    {
        await Eventually(() => _terminal.Connected.Count > 0);
        chat.Draft = text;
        await chat.Send(Token);
        await Eventually(() => _terminal.Sent.Any(static m => m.Contains("Enter", StringComparison.Ordinal)));
    }

    private static async Task Eventually(Func<bool> done)
    {
        for (var i = 0; i < 250 && !done(); i++)
        {
            await Task.Delay(20, Token);
        }

        Assert.True(done());
    }
}
