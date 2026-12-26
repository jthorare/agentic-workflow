using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>Giving the agent in a terminal a file (issue 6083): the bytes go to Sindri, the stored path goes to the terminal as one paste, never Enter.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalAttachTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TerminalFile Picture(long? length = null) => new("shot.png", length ?? 4, static _ => Task.FromResult(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));

    // why: the view attaches only while its socket runs, so the act happens from the first frame drawn
    private static async Task<(TerminalFixture F, FakeTerminalConnector Socket)> Live(Func<TerminalViewViewModel, Task> act)
    {
        var f = new TerminalFixture();
        f.View.Open(TerminalFixture.Lane("ideas"), TerminalOpenIntent.Look);
        var socket = new FakeTerminalConnector();
        Task? acting = null;
        var session = new TerminalSession(socket, f.View, _ => acting ??= act(f.View));
        await session.Run(new TerminalOpen(_api, "claude-code", "ideas", 120, 36), Token);
        await (acting ?? Task.CompletedTask);
        return (f, socket);
    }

    private static IEnumerable<string> Pastes(FakeTerminalConnector socket) => socket.Sent.Where(static m => m.Contains("\"paste\"", StringComparison.Ordinal));

    [Fact]
    public async Task Pasted_picture_reaches_the_agent_as_a_path()
    {
        var (f, socket) = await Live(view => view.Attach([Picture()], Token));

        var (session, name, bytes) = Assert.Single(socket.Kept);
        Assert.Equal(("claude-code/ideas", "shot.png", 4), (session, name, bytes.Length));
        Assert.Equal([TerminalSocketMessages.Paste(socket.StoredPath + " ")], Pastes(socket), StringComparer.Ordinal);
        Assert.DoesNotContain(socket.Sent, static m => m.Contains("Enter", StringComparison.Ordinal));
        Assert.Empty(f.View.AttachLine);
    }

    [Fact]
    public async Task File_over_20_MB_is_refused_and_nothing_is_typed()
    {
        var (f, socket) = await Live(view => view.Attach([Picture((20L * 1024 * 1024) + 1)], Token));

        Assert.Empty(socket.Kept);
        Assert.Empty(Pastes(socket));
        Assert.Equal(Labels.TerminalFileTooBig, f.View.AttachLine);
    }

    [Fact]
    public async Task A_refused_upload_shows_why_and_types_nothing()
    {
        var f = new TerminalFixture();
        f.View.Open(TerminalFixture.Lane("ideas"), TerminalOpenIntent.Look);
        var socket = new FakeTerminalConnector { Refusal = "Only the owner may do this: giving an agent a file" };
        Task? acting = null;
        var session = new TerminalSession(socket, f.View, _ => acting ??= f.View.Attach([Picture()], Token));

        await session.Run(new TerminalOpen(_api, "claude-code", "ideas", 120, 36), Token);
        await (acting ?? Task.CompletedTask);

        Assert.Empty(Pastes(socket));
        Assert.Contains("Only the owner", f.View.AttachLine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_line_says_it_is_sending_before_the_upload_answers()
    {
        var held = new TaskCompletionSource();
        var during = string.Empty;
        var (f, _) = await Live(async view =>
        {
            var file = new TerminalFile("a.png", 4, async _ =>
            {
                await held.Task;
                return [1, 2, 3, 4];
            });
            var sending = view.Attach([file], Token);
            during = view.AttachLine;
            held.SetResult();
            await sending;
        });

        Assert.Equal(Labels.TerminalFileSending, during);
        Assert.Empty(f.View.AttachLine);
    }
}
