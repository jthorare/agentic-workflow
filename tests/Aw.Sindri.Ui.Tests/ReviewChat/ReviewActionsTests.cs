using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewChat;

/// <summary>The custom buttons of the review bar (#5525 R3): kept per viewer, a shell button sends its raw command and the PR's values to Sindri (which quotes them), a workflow button starts the workflow with the values as data.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewActionsTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7474");
    private readonly FakeSindriApi _fake = new();
    private readonly Preferences _prefs = new(new InMemoryPreferencesStore());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ReviewActionsViewModel Actions(string head = "feat/retry")
    {
        var actions = new ReviewActionsViewModel(_fake, _prefs);
        actions.Bind(new ReviewActionTarget(_api, "acme/api", 7, "https://github.com/acme/api/pull/7", head, "main"));
        return actions;
    }

    [Fact]
    public async Task Added_buttons_are_kept_and_shown_again_next_time()
    {
        var actions = Actions();
        (actions.NewLabel, actions.NewCommand) = ("Checkout", "gh pr checkout {number} -R {repo}");

        Assert.True(actions.Add());
        await _prefs.Flush();

        var later = Actions();
        await later.Load(Token);
        Assert.Equal(["Checkout"], later.Buttons.Select(static b => b.Label), StringComparer.Ordinal);
        Assert.True(later.HasButtons);
        later.Remove(later.Buttons[0]);
        await _prefs.Flush();
        Assert.Empty((await _prefs.Load(Token)).ReviewsChat?.Actions ?? []);
    }

    [Fact]
    public void A_button_needs_a_label_and_a_command()
    {
        var actions = Actions();
        (actions.NewLabel, actions.NewCommand) = ("", "ls");

        Assert.False(actions.Add());
        Assert.Equal(Labels.ReviewActionInvalid, actions.Outcome);
        (actions.NewLabel, actions.NewCommand) = ("Ls", "  ");
        Assert.False(actions.Add());
        Assert.Empty(actions.Buttons);
    }

    [Fact]
    public async Task A_shell_button_sends_its_command_untouched_with_the_values_and_shows_the_outcome()
    {
        var actions = Actions(head: "x'; rm -rf ~; '");
        (actions.NewLabel, actions.NewCommand) = ("Switch", "git switch {head}");
        _ = actions.Add();

        await actions.Run(actions.Buttons[0], Token);

        var (repo, number, send) = Assert.Single(_fake.ReviewActionSends);
        Assert.Equal(("acme/api", 7, "git switch {head}", "x'; rm -rf ~; '", "main", "https://github.com/acme/api/pull/7"), (repo, number, send.Command, send.Head, send.Base, send.Url));
        Assert.Equal("Switch: done", actions.Outcome);
        Assert.StartsWith("ran: gh pr checkout", actions.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_script_and_a_refusal_are_shown_in_words()
    {
        var actions = Actions();
        (actions.NewLabel, actions.NewCommand) = ("Fail", "false");
        _ = actions.Add();
        _fake.ReviewActionAnswer = RouteAnswer.Api("reviews-action", "failed");

        await actions.Run(actions.Buttons[0], Token);
        Assert.Equal("Fail: failed (exit 3)", actions.Outcome);

        _fake.ReviewActionAnswer = RouteAnswer.Api("reviews-action", "session");
        await actions.Run(actions.Buttons[0], Token);
        Assert.StartsWith("Fail: /sindri/reviews/acme/api/7/action answered", actions.Outcome, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_workflow_button_starts_the_workflow_with_the_pr_values_as_json()
    {
        var actions = Actions();
        actions.NewIsWorkflow = true;
        (actions.NewLabel, actions.NewCommand) = ("Triage", "triage-pr");
        _ = actions.Add();

        await actions.Run(actions.Buttons[0], Token);

        var (slug, payload) = Assert.Single(_fake.StartedWorkflowPayloads);
        Assert.Equal("triage-pr", slug);
        Assert.Contains("\"repo\":\"acme/api\"", payload, StringComparison.Ordinal);
        Assert.Contains("\"number\":7", payload, StringComparison.Ordinal);
        Assert.Contains("\"head\":\"feat/retry\"", payload, StringComparison.Ordinal);
        Assert.Empty(_fake.ReviewActionSends);
        Assert.Equal("Triage: workflow started", actions.Outcome);
    }
}
