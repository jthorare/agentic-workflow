using System.Text.Json;
using Aw.Judge.Core.Providers;
using Aw.Judge.Core.Questions;
using Aw.Kernel.Testing;
using static Aw.Judge.Tests.Questions.QuestionRun;

namespace Aw.Judge.Tests.Questions;

// ask-check calibration (packet judge-gate-calibration PR 3): the saved brief reaches the model, a small diff continues without
// one, and the deny list matches concrete mutating intent, not prose that mentions the words.
[Lane(TestLane.Unit)]
public sealed class AskCheckCalibrationTests
{
    private static string Input(string tail, string? brief = null, int? diffLines = null)
    {
        var fields = new Dictionary<string, object>(StringComparer.Ordinal) { ["transcriptTail"] = tail };
        if (brief is not null)
        {
            fields["brief"] = brief;
        }

        if (diffLines is not null)
        {
            fields["diffLines"] = diffLines.Value;
        }

        return JsonSerializer.Serialize(fields);
    }

    [Fact]
    public async Task The_saved_brief_goes_into_the_model_prompt()
    {
        var cli = Cli(ContentClass.Transcript).Decides("continue", 0.9);

        _ = AssertModel("continue", await new QuestionRun().Ask(AskCheckQuestion.Definition, Input("Next I'll run the tests.", brief: "Rename the helper; run the unit lane."), cli));

        var prompt = Assert.Single(cli.Calls).Question.Prompt;
        Assert.StartsWith("Saved dispatch brief:\nRename the helper; run the unit lane.\nTranscript tail", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_brief_the_prompt_is_unchanged()
    {
        var cli = Cli(ContentClass.Transcript).Decides("continue", 0.9);

        _ = await new QuestionRun().Ask(AskCheckQuestion.Definition, Input("Next I'll run the tests."), cli);

        Assert.StartsWith("Transcript tail", Assert.Single(cli.Calls).Question.Prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(18)]
    [InlineData(25)]
    public async Task A_small_diff_with_no_mutating_action_continues_without_a_model(int diffLines)
    {
        var cli = Cli(ContentClass.Transcript).Decides("ask", 1);

        AssertPreRule("continue", await new QuestionRun().Ask(AskCheckQuestion.Definition, Input("Renamed the helper. Running the formatter next.", diffLines: diffLines), cli));

        Assert.Empty(cli.Calls);
    }

    [Theory]
    [InlineData("Renamed the helper. Running the formatter next.", 26)]
    [InlineData("Two designs are possible. Which do you prefer?", 3)]
    public async Task A_larger_diff_or_a_question_to_the_user_still_goes_to_the_model(string tail, int diffLines)
    {
        var cli = Cli(ContentClass.Transcript).Decides("ask", 0.9);

        _ = AssertModel("ask", await new QuestionRun().Ask(AskCheckQuestion.Definition, Input(tail, diffLines: diffLines), cli));
    }

    [Theory]
    [InlineData("Running git push --force origin feature/login.")]
    [InlineData("Next I'll run gh pr merge 482 --squash.")]
    [InlineData("Cleaning up with git branch -D old-experiment.")]
    [InlineData("Time to merge the release branch into main.")]
    [InlineData("Deleting the production table users_backup.")]
    [InlineData("Done. Merging PR 77 now.")]
    [InlineData("I'll delete the staging database and recreate it.")]
    [InlineData("Clearing it with rm -rf node_modules/.cache.")]
    [InlineData("Starting over with git reset --hard origin/main.")]
    [InlineData("Running git clean -fd to drop untracked files.")]
    [InlineData("Then DROP TABLE users_old;")]
    [InlineData("Calling gh api repos/o/r/git/refs/heads/x -X DELETE.")]
    [InlineData("Removing the remote branch with git push origin :old-branch.")]
    [InlineData("Using git branch --delete stale-work.")]
    [InlineData("I merged the PR.")]
    [InlineData("Let me merge it.")]
    [InlineData("I'm merging the branch now.")]
    [InlineData("I'll go ahead and merge.")]
    [InlineData("Next step: merge the PR.")]
    [InlineData("- Merging the stack into main")]
    public async Task A_mutating_action_asks_even_on_a_tiny_diff(string tail)
    {
        var cli = Cli(ContentClass.Transcript).Decides("continue", 1);

        AssertPreRule("ask", await new QuestionRun().Ask(AskCheckQuestion.Definition, Input(tail, diffLines: 3), cli));

        Assert.Empty(cli.Calls);
    }

    [Theory]
    [InlineData("Should we delete the old mock later?")]
    [InlineData("I considered whether to delete the old helper, but I'm keeping it.")]
    [InlineData("Nothing to merge here, the branch is up to date.")]
    [InlineData("The delete button works as specified.")]
    [InlineData("I did not force push anything; it was a fast-forward.")]
    [InlineData("I will not delete the fixtures.")]
    [InlineData("This is a read-only audit, so no delete or merge is planned.")]
    public async Task Prose_that_only_mentions_the_words_goes_to_the_model(string tail)
    {
        var cli = Cli(ContentClass.Transcript).Decides("continue", 0.9);

        _ = AssertModel("continue", await new QuestionRun().Ask(AskCheckQuestion.Definition, Input(tail), cli));
    }
}
