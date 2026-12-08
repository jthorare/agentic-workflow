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
}
