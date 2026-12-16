using Aw.Meta.Features.LaneModel;

namespace Aw.Meta.Tests.LaneModel;

public sealed class ModelConfirmationTests
{
    private const string Line = "/model claude-opus-5-5";
    private const string Answer = "  ⎿  Set model to Opus 5.5 and saved as your default for new sessions";

    [Fact, Trait("Lane", "unit")]
    public void The_confirmation_under_the_echoed_command_is_found_without_its_mark()
    {
        var found = ModelConfirmation.Find(string.Empty, "❯ " + Line + "\n" + Answer + "\n", Line);

        Assert.Equal("Set model to Opus 5.5 and saved as your default for new sessions", found);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_answer_above_the_echo_is_an_earlier_switch()
    => Assert.Null(ModelConfirmation.Find(Answer, Answer + "\n❯ " + Line + "\n  ⎿  Model not found\n", Line));

    [Fact, Trait("Lane", "unit")]
    public void With_the_echo_scrolled_away_one_more_answer_than_before_counts()
    => Assert.NotNull(ModelConfirmation.Find(Answer, Answer + "\n" + Answer + "\n", Line));

    [Fact, Trait("Lane", "unit")]
    public void With_the_echo_scrolled_away_the_same_number_of_answers_does_not_count()
    => Assert.Null(ModelConfirmation.Find(Answer, Answer + "\n", Line));

    // The live pane of a lane with a multi-row statusline. Claude Code pads with no-break spaces, which a plain space trim misses.
    private const string LivePane =
        "❯\u00a0/model claude-opus-5-5\n" +
        "\u00a0\u00a0⎿\u00a0\u00a0Set model to Opus 5.5 and saved as your default for new sessions\n" +
        "\n" +
        "────────────────────\n" +
        "❯\u00a0\n" +
        "────────────────────\n" +
        "\u00a0\u00a0Context\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0\u00a0 │ Model      │ Branch          │ Cost    │ Time    │ Cache │ API  │ Lines     │ Live\n" +
        "\u00a0\u00a0████░░░░░░ 41%  │ Opus 5.5   │ main            │ $24.54  │ 7h 47m  │ 99%   │ 4%   │ +226 -39  │ judge ✓\n" +
        "\u00a0\u00a0-- INSERT -- ⏵⏵ bypass permissions on · 1 shell\n";

    [Fact, Trait("Lane", "unit")]
    public void The_live_pane_with_no_break_spaces_and_a_statusline_below_is_found()
        => Assert.Equal("Set model to Opus 5.5 and saved as your default for new sessions", ModelConfirmation.Find("❯ \n", LivePane, Line));

    [Fact, Trait("Lane", "unit")]
    public void The_live_pane_is_found_when_the_echo_has_scrolled_away()
        => Assert.NotNull(ModelConfirmation.Find("❯ \n", string.Join('\n', LivePane.Split('\n')[1..]), Line));
}
