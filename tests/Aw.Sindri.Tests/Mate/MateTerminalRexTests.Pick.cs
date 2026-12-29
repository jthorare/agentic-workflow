using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

// The Mate in Rex, and lists to pick from that appear while the text waits for its Enter (issue 7040).
public sealed partial class MateTerminalRexTests
{
    // why: the agent can ask for a permission while the text waits for its Enter, and the Enter would answer it
    [Fact]
    public async Task A_question_that_appears_in_the_pause_gets_no_enter()
    {
        Assert.Equal(MateSend.Uncertain, await Send(Empty, Question, Question, Question, Question));
        Assert.DoesNotContain("send-key", Verbs, StringComparer.Ordinal);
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

        Assert.Equal(MateSend.Uncertain, await Type("1. Yes", Unframed(string.Empty), asked, asked, asked, asked));
        Assert.DoesNotContain("send-key", Verbs, StringComparer.Ordinal);
    }

    private static string Unframed(string text) => "\u203a " + text + "\n\n  model \u00b7 dir\n";
}
