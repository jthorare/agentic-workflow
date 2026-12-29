using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewChat;

/// <summary>The review chat's terminal has the size of its pane (#7056): the pane fits while the start is still in flight, so what it said before the socket opened goes to each new socket.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewChatFitTests : IDisposable
{
    private static readonly Uri _api = new("http://127.0.0.1:7474");
    private readonly FakeSindriApi _fake = new();
    private readonly FakeTerminalConnector _terminal = new() { Script = ["""{"t":"ready","v":1}"""], StaysOpen = true };
    private readonly ReviewChatViewModel _chat;

    public ReviewChatFitTests()
    {
        _chat = new ReviewChatViewModel(_fake, new Preferences(new InMemoryPreferencesStore()), _terminal, () => "act0123456789abc");
        Show(7);
    }

    public void Dispose() => _chat.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Show(int number) => _chat.Bind(_api, "acme/demo", number, "https://github.com/acme/demo/pull/7", "Add retry budget");

    private static async Task Eventually(Func<bool> done, string what)
    {
        for (var i = 0; i < 250 && !done(); i++)
        {
            await Task.Delay(20, Token);
        }

        Assert.True(done(), what);
    }

    [Fact]
    public async Task A_size_and_attention_from_before_the_socket_opened_go_out_once_it_is_ready()
    {
        await _chat.Fit(45, 40);
        await _chat.Attend(TerminalAttention.Focused);

        await _chat.Start(Token);

        await Eventually(() => _terminal.Sent.Count == 2, "the socket never got the pane's size and attention");
        Assert.Equal([TerminalSocketMessages.Size(45, 40), TerminalSocketMessages.Attention(TerminalAttention.Focused)], _terminal.Sent);
        Assert.Equal((45, 40), (_terminal.Opens[0].Cols, _terminal.Opens[0].Rows));
    }

    [Fact]
    public async Task Coming_back_to_the_pull_request_gives_the_new_socket_the_size_again()
    {
        await _chat.Start(Token);
        await _chat.Fit(45, 40);
        await Eventually(() => _terminal.Sent.Count == 1, "the first socket never got the pane's size");
        Show(8);

        Show(7);

        await Eventually(() => _terminal.Opens.Count == 2 && _terminal.Sent.Count == 2, "the second socket never got the pane's size");
        Assert.Equal([TerminalSocketMessages.Size(45, 40), TerminalSocketMessages.Size(45, 40)], _terminal.Sent);
    }
}
