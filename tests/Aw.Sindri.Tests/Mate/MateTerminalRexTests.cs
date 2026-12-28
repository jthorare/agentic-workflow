using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>Typing into a Mate that runs in Rex (issue 5668), against a made-up `rex`: a real one was never tried.</summary>
[Lane(TestLane.Integration)]
public sealed class MateTerminalRexTests : IDisposable
{
    private const string Rule = "\u2500\u2500\u2500\u2500";
    private const string Empty = "\u001b[2mdone\u001b[0m\n" + Rule + "\n\u001b[1m\u276F\u001b[0m \n" + Rule + "\n";
    private const string Holding = "done\n" + Rule + "\n\u276F hello Mate\n" + Rule + "\n";
    private const string Question = "Which one?\n\u001b[36m\u276F 1. Yes\u001b[0m\n  2. No\n";
    private const string NoBox = "some other screen\n";

    private readonly string _bin = Directory.CreateTempSubdirectory("aw-mate-rex-").FullName;
    private readonly Queue<string?> _screens = new();
    private readonly FakeToolRunner _rex;
    private readonly FakeProcessTable _processes = new FakeProcessTable().With(new ProcessEntry(7, 1, "claude", 0, 100), InBlock("blk_1"));
    private string? _fails;
    private Action<string>? _on;

    public MateTerminalRexTests()
    {
        File.WriteAllText(Path.Combine(_bin, "rex"), string.Empty);
        _rex = new FakeToolRunner((_, arguments) =>
        {
            _on?.Invoke(arguments[3]);
            if (string.Equals(arguments[3], _fails, StringComparison.Ordinal))
            {
                return ToolRun.TimedOut;
            }

            return !string.Equals(arguments[3], "capture", StringComparison.Ordinal) ? new ToolRun(ToolOutcome.Exited, 0, "")
                : _screens.Dequeue() is { } screen ? new ToolRun(ToolOutcome.Exited, 0, screen)
                : ToolRun.TimedOut;
        });
    }

    private string[] Verbs => [.. _rex.Calls.Select(static c => c.Arguments[3])];

    public void Dispose() => Directory.Delete(_bin, recursive: true);

    [Fact]
    public async Task A_message_that_left_the_box_is_delivered()
    {
        Assert.Equal(MateSend.Delivered, await Send(Empty, Holding, Empty));

        Assert.Equal(["capture", "send", "capture", "send-key", "capture"], Verbs, StringComparer.Ordinal);
        Assert.Equal("hello Mate", _rex.Inputs[1]);
        Assert.All(_rex.Calls, static c => Assert.DoesNotContain(c.Arguments, static a => a.Contains("hello", StringComparison.Ordinal)));   // why: other users can read a process's arguments
        Assert.All(_rex.Calls, static c => Assert.True(c.Arguments.Contains("sess-1", StringComparer.Ordinal) && c.Arguments.Contains("blk_1", StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData(Holding, MateSend.Uncertain)]
    [InlineData(NoBox, MateSend.Sent)]
    [InlineData(null, MateSend.Sent)]
    public async Task A_box_that_holds_the_text_or_cannot_be_read_is_never_called_delivered(string? after, MateSend expected) => Assert.Equal(expected, await Send(Empty, Holding, after));

    [Fact]
    public async Task A_question_with_numbered_answers_gets_nothing_typed()
    {
        Assert.Equal(MateSend.Asking, await Send(Question));
        Assert.Equal(["capture"], Verbs, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_rex_that_does_not_answer_gets_nothing_typed()
    {
        Assert.Equal(MateSend.Refused, await Send([null]));
        Assert.Equal(["capture"], Verbs, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("send")]
    [InlineData("send-key")]
    public async Task Typing_that_breaks_off_is_uncertain(string verb)
    {
        _fails = verb;

        Assert.Equal(MateSend.Uncertain, await Send(Empty, Holding));
    }

    [Fact]
    public async Task Without_rex_nothing_is_typed()
    {
        File.Delete(Path.Combine(_bin, "rex"));

        Assert.Equal(MateSend.Refused, await Send(Empty));
        Assert.Empty(_rex.Calls);
    }

    [Fact]
    public async Task Another_process_in_the_block_gets_nothing()
    {
        _processes.Exit(7);
        _ = _processes.With(new ProcessEntry(7, 1, "claude", 0, 999), InBlock("blk_1"));   // the pid was used again

        Assert.Equal(MateSend.Refused, await Send(Empty));
        Assert.DoesNotContain("send", Verbs, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_process_of_another_block_gets_nothing()
    {
        _ = _processes.With(new ProcessEntry(7, 1, "claude", 0, 100), InBlock("blk_2"));

        Assert.Equal(MateSend.Refused, await Send(Empty));
        Assert.DoesNotContain("send", Verbs, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_mate_that_ends_after_the_text_gets_no_enter()
    {
        _on = verb =>
        {
            if (string.Equals(verb, "send", StringComparison.Ordinal))
            {
                _processes.Exit(7);
            }
        };

        Assert.Equal(MateSend.Uncertain, await Send(Empty));
        Assert.DoesNotContain("send-key", Verbs, StringComparer.Ordinal);
    }

    // why: the agent can ask for a permission while the text waits for its Enter, and the Enter would answer it (issue 7040)
    [Fact]
    public async Task A_question_that_appears_in_the_pause_gets_no_enter()
    {
        Assert.Equal(MateSend.Uncertain, await Send(Empty, Question));
        Assert.DoesNotContain("send-key", Verbs, StringComparer.Ordinal);
    }

    // why: the Mate keeps sending when the second look can't be had, as it did before
    [Fact]
    public async Task A_screen_that_cant_be_read_in_the_pause_still_gets_enter()
    {
        Assert.Equal(MateSend.Delivered, await Send(Empty, null, Empty));
        Assert.Contains("send-key", Verbs, StringComparer.Ordinal);
    }

    // why: a Codex box without a rule shows a numbered answer like a list to pick from
    [Fact]
    public async Task A_numbered_answer_in_an_unframed_box_gets_enter()
    {
        Assert.Equal(MateSend.Sent, await Type("1. yes 2. no", Unframed(string.Empty), Unframed("1. yes 2. no"), Unframed(string.Empty)));
        Assert.Contains("send-key", Verbs, StringComparer.Ordinal);
    }

    // why: the list's first option reads like the text that was typed
    [Fact]
    public async Task A_question_over_a_numbered_answer_gets_no_enter()
    {
        const string asked = "  Do you want to proceed?\n\u203a 1. Yes\n\n  Runs the command\n  2. No\n";

        Assert.Equal(MateSend.Uncertain, await Type("1. Yes", Unframed(string.Empty), asked));
        Assert.DoesNotContain("send-key", Verbs, StringComparer.Ordinal);
    }

    private static string Unframed(string text) => "\u203a " + text + "\n\n  model \u00b7 dir\n";

    private static Dictionary<string, string> InBlock(string block) => new(StringComparer.Ordinal) { ["REX_BLOCK"] = block };

    private Task<MateSend> Send(params string?[] screens) => Type("hello Mate", screens);

    private async Task<MateSend> Type(string line, params string?[] screens)
    {
        foreach (var screen in screens)
        {
            _screens.Enqueue(screen);
        }

        var terminal = new MateTerminal(new TmuxSessionHost(new TmuxHostOptions(Executable: Path.Combine(_bin, "no-tmux"))), new RexCli(_rex, name => string.Equals(name, "PATH", StringComparison.Ordinal) ? _bin : null, []), _processes, TimeProvider.System, new FakeMateStart());
        return await terminal.Send(new MateTarget(new MateRexBlock("sess-1", "blk_1"), 7, 100), line, TestContext.Current.CancellationToken);
    }
}
