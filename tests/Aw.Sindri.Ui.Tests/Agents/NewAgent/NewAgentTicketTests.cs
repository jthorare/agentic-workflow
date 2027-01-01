using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.NewAgent;

/// <summary>The ticket field of the New agent form (issue 6113): it goes to the agent as the first line of the prompt.</summary>
[Lane(TestLane.Unit)]
public sealed class NewAgentTicketTests
{
    private readonly FakeNewAgentRoute _route = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private NewAgentFormViewModel Form()
    {
        var form = new NewAgentFormViewModel(
            () => new Uri("http://127.0.0.1:7480"), _route, new FakeClipboard(), [new RepoChoice("sindri", Onboarded: true)], new NewAgentDefaults(Repo: null, Agent: null), () => "act000001");
        form.Open();
        return form;
    }

    [Theory]
    [InlineData("#12", "fix it", "Ticket: #12\n\nfix it")]
    [InlineData(" 12 ", "fix it", "Ticket: #12\n\nfix it")]
    [InlineData("ABC-7", "", "Ticket: ABC-7")]
    [InlineData("  ", "fix it", "fix it")]
    public async Task The_ticket_is_sent_as_the_first_line_of_the_prompt(string ticket, string prompt, string sent)
    {
        var form = Form();
        form.Ticket = ticket;
        form.Prompt = prompt;

        await form.Start(background: false, Token);

        Assert.Equal(sent, Assert.Single(_route.Sent).Prompt);
    }

    [Fact]
    public void The_limit_counts_the_ticket_line_too()
    {
        var form = Form();
        form.Prompt = new string('x', 8000);
        form.Ticket = "#12";

        Assert.Equal((false, "8,013 / 8,000"), (form.CanStart, form.PromptCount));
    }

    [Fact]
    public async Task A_start_clears_the_ticket_with_the_prompt()
    {
        var form = Form();
        form.Ticket = "#12";

        await form.Start(background: true, Token);

        Assert.Equal(string.Empty, form.Ticket);
    }
}
