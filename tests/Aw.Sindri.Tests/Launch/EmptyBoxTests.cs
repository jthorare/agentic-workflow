using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>When an agent's input box counts as empty.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class EmptyBoxTests
{
    [Theory(Timeout = 60_000)]
    [InlineData("", true)]
    [InlineData("my own words", false)]
    public async Task Only_a_box_without_typed_words_is_empty(string box, bool empty)
    {
        using var claude = new FakeClaudePrompt("insert", box: box, suggestion: "run the tests now");
        using var home = new TempHome();

        Assert.Equal(empty, await new TmuxCardReplyTerminal(claude.Host, home.Path, new FakeLaunchFiles()).HasEmptyBox(A.FirstLaunchId, TestContext.Current.CancellationToken));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("Which model?\n\u276F Large\n  Small\n")]
    [InlineData("\u2500\u2500\u2500\n\u276F \n\u2500\u2500\u2500\nWhich model?\n  \u276F Large\n    Small\n")]
    [InlineData("\u2500\u2500\u2500\n\u203A \n\u2500\u2500\u2500\n")]
    [InlineData("Loading\n")]
    public async Task Another_screen_is_no_empty_box(string screen)
    {
        using var claude = new FakeClaudePrompt("insert", next: screen);
        var session = new HostRef(HostKind.Tmux, "snd-keys");
        _ = await claude.Host.SendLine(session, "/model", TestContext.Current.CancellationToken);

        Assert.False(await claude.Host.ShowsEmptyBox(session, TestContext.Current.CancellationToken));
    }
}
