using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sessions;
using HostKind = Aw.Sindri.Core.Launch.HostKind;

namespace Aw.Sindri.Tests.Mate;

// Codex sometimes draws its input box without a rule, where a numbered answer looks like a list to pick from.
public sealed partial class SessionTypingScreenTests
{
    private const string Ask = "  Do you want to proceed?\n\u203a 1. Yes";
    private const string Long = "1. yes, and please also run the integration lane for the shop before you merge it";

    // why: it is how an agent's numbered questions are answered
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_numbered_answer_in_an_unframed_box_is_submitted(bool chat)
    {
        var host = Host(shownAfterText: Unframed("1. yes 2. no"), shownBefore: Unframed(string.Empty));

        await TypeInto(host, chat, "1. yes 2. no");

        Assert.Equal(2, Keys().Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_long_numbered_answer_that_wraps_is_still_ours(bool chat)
    {
        var wrapped = Unframed("1. yes, and please also run the integration\n  lane for the shop before you merge it");
        var host = Host(shownAfterText: wrapped, shownBefore: Unframed(string.Empty));

        await TypeInto(host, chat, Long);

        Assert.Equal(2, Keys().Length);
    }

    // why: each list's first option reads like the text that was typed
    [Theory]
    [InlineData(false, "\n  2. No\n")]
    [InlineData(true, "\n  2. No\n")]
    [InlineData(false, "\n  and keep going\n  2. No\n")]   // option 1 wraps
    [InlineData(true, "\n  and keep going\n  2. No\n")]
    [InlineData(false, "\n\n  Runs the command\n  2. No\n")]   // a description follows
    [InlineData(true, "\n\n  Runs the command\n  2. No\n")]
    [InlineData(false, "\n  2. N")]   // option 2 is cut off at the bottom
    [InlineData(true, "\n  2. N")]
    [InlineData(true, "")]   // option 2 is off the screen
    public async Task A_question_over_a_numbered_answer_gets_no_enter(bool chat, string rest)
    {
        var host = Host(shownAfterText: Ask + rest, shownBefore: Unframed(string.Empty));

        await TypeInto(host, chat, "1. Yes");

        _ = Assert.Single(Keys());
    }

    // why: a list without numbers holds the typed text too, and our Enter would confirm it
    [Theory]
    [InlineData("\n  No\n")]
    [InlineData("\n\n  No\n")]
    [InlineData("")]
    public async Task A_list_without_numbers_that_holds_the_text_gets_no_enter(string rest)
    {
        var host = Host(shownAfterText: "  Continue?\n\u276F Yes" + rest, shownBefore: Unframed(string.Empty));

        await TypeInto(host, chat: true, "Yes");

        _ = Assert.Single(Keys());
    }

    // why: with no footer on either screen, nothing tells the box from a list whose other options are off the screen
    [Theory]
    [InlineData(true)]
    public async Task An_empty_footer_does_not_make_a_numbered_line_ours(bool chat)
    {
        var host = Host(shownAfterText: Ask, shownBefore: "\u203a \n");

        await TypeInto(host, chat, "1. Yes");

        _ = Assert.Single(Keys());
    }

    // why: what was already said is drawn with the same mark as the input box
    [Theory]
    [InlineData("\u203a hello\n\n\u2022 Done.\n  Nothing else.\n")]
    [InlineData("\u203a hello\n\n  one\n  two\n  three\n  four\n")]
    public async Task An_old_message_is_not_taken_for_the_input_box(string screen)
    {
        var typing = new SessionTyping(Host(shownBefore: screen), _processes);

        Assert.Equal(MateSend.Unreadable, await typing.Send("sindri-acme", 7, 100, codex: true, "hello", TestContext.Current.CancellationToken));
        Assert.Empty(Keys());
    }

    // why: only Codex draws its box without a frame, so for any other agent such a screen is something else
    [Fact]
    public async Task Another_agent_than_codex_gets_no_text_without_a_frame()
    {
        var typing = new SessionTyping(Host(shownAfterText: Unframed("hello"), shownBefore: Unframed(string.Empty)), _processes);

        Assert.Equal(MateSend.Unreadable, await typing.Send("sindri-acme", 7, 100, codex: false, "hello", TestContext.Current.CancellationToken));
        Assert.Empty(Keys());
    }

    private static string Unframed(string text) => "\u203a " + text + "\n\n  model \u00b7 dir\n";

    // why: a card reply types without the chat's extra care
    private async Task TypeInto(TmuxSessionHost host, bool chat, string line)
    {
        if (chat)
        {
            _ = await new SessionTyping(host, _processes).Send("sindri-acme", 7, 100, codex: true, line, TestContext.Current.CancellationToken);
            return;
        }

        _ = await host.SendReply(new HostRef(HostKind.Tmux, "snd-card"), line, TestContext.Current.CancellationToken);
    }
}
