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

    // why: the view attaches only while its socket runs, so the act starts at the first frame drawn and the socket stays open until the act has ended
    private static async Task<(TerminalFixture F, FakeTerminalConnector Socket)> Live(Func<TerminalViewViewModel, Task> act, bool held = false, string? refusal = null)
    {
        var f = new TerminalFixture();
        f.View.Open(TerminalFixture.Lane("ideas"), TerminalOpenIntent.Look);
        var socket = new FakeTerminalConnector { Held = held, Refusal = refusal, StaysOpen = true };
        var started = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = true;
        var session = new TerminalSession(socket, f.View, _ =>
        {
            if (first)
            {
                first = false;
                started.SetResult(act(f.View));
            }
        });

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var running = session.Run(new TerminalOpen(_api, "claude-code", "ideas", 120, 36), stop.Token);
        await started.Task.Unwrap().WaitAsync(Token);
        await stop.CancelAsync();
        await running;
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
        var (f, socket) = await Live(view => view.Attach([Picture()], Token), refusal: "Only the owner may do this: giving an agent a file");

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

    [Fact]
    public async Task A_second_picture_pasted_while_the_first_uploads_is_typed_after_it()
    {
        var first = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (f, socket) = await Live(async view =>
        {
            var one = view.Attach([new TerminalFile("one.png", 4, _ => first.Task)], Token);
            var two = view.Attach([Picture()], Token);
            Assert.Equal(Labels.TerminalFileSending, view.AttachLine);
            first.SetResult([1, 2]);
            await Task.WhenAll(one, two);
        });

        Assert.Equal(["one.png", "shot.png"], socket.Kept.Select(static k => k.Name), StringComparer.Ordinal);
        Assert.Equal(2, Pastes(socket).Count());
        Assert.Empty(f.View.AttachLine);
    }

    [Fact]
    public void A_held_path_is_read_off_the_answer()
    {
        var answer = TerminalAttachmentMessages.Answer(ok: true, 200, """{"id":"att_1","path":"/a/att_1.png","held":true}""");

        Assert.True(answer.Held);
    }

    [Fact]
    public async Task A_held_path_stays_through_the_answer_and_the_next_file_until_it_is_dismissed()
    {
        var (f, socket) = await Live(
            async view =>
            {
                await view.Attach([Picture()], Token);
                _ = view.SendKey("1");
                await view.Attach([Picture()], Token);
            },
            held: true);

        Assert.Empty(Pastes(socket));
        Assert.Equal(Labels.TerminalFileHeld + Short(socket) + " " + Short(socket), f.View.HeldLine);
        Assert.Equal(socket.StoredPath + " " + socket.StoredPath, f.View.HeldPaths);

        f.View.ForgetHeld();

        Assert.Empty(f.View.HeldLine);
    }

    [Fact]
    public async Task A_held_path_is_not_shown_over_the_next_session_and_is_there_on_the_way_back()
    {
        var (f, socket) = await Live(view => view.Attach([Picture()], Token), held: true);

        f.View.SwitchTo(TerminalFixture.Lane("qa"));

        Assert.Empty(f.View.HeldLine);

        f.View.SwitchTo(TerminalFixture.Lane("ideas"));

        Assert.Equal(Labels.TerminalFileHeld + Short(socket), f.View.HeldLine);
    }

    [Fact]
    public async Task A_file_never_goes_to_the_session_shown_before()
    {
        var (f, socket) = await Live(static _ => Task.CompletedTask);

        f.View.SwitchTo(TerminalFixture.Lane("qa"));
        await f.View.Attach([Picture()], Token);

        Assert.Empty(socket.Kept);
        Assert.Equal(Labels.TerminalFileNoTerminal, f.View.AttachLine);
    }

    // why: a whole path takes four rows over a narrow terminal; Copy still gives all of it
    private static string Short(FakeTerminalConnector socket) => Path.GetFileName(socket.StoredPath);

    // why: the server's route test posts the same file, so the two sides can't drift apart
    [Fact]
    public void The_apps_request_body_is_the_one_the_server_test_posts()
    {
        var body = TerminalAttachmentMessages.Request("claude-code/hand-1", "shot.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A]);

        Assert.Equal(File.ReadAllText(Fixture()).TrimEnd(), System.Text.Encoding.UTF8.GetString(body));
    }

    private static string Fixture()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "AgenticWorkflow.slnx")))
        {
            folder = Path.GetDirectoryName(folder) ?? throw new InvalidOperationException("no AgenticWorkflow.slnx above the test binaries");
        }

        return Path.Combine(folder, "tests", "fixtures", "attachments", "app-request.json");
    }

}
