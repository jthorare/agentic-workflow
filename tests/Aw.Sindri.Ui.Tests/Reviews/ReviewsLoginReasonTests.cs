using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Reviews;
using static Aw.Sindri.Ui.Tests.Reviews.ReviewsFixture;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>A GitHub connection that gave no login (#2936): the prompt says why and offers the fix for that reason.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsLoginReasonTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ReviewsPageViewModel> Prompt(string reason)
    {
        var list = Golden("no-login");
        list["loginPrompt"]!["reason"] = JsonValue.Create(reason);
        _f.Serve(list);
        return await _f.Shown(Token);
    }

    [Theory]
    [InlineData("none", "Sindri couldn't read your login from GitHub (github:work).", true, false, true)]
    [InlineData("signIn", "GitHub turned down Sindri's sign-in for github:work.", true, false, false)]
    [InlineData("unreachable", "GitHub didn't answer for github:work.", false, true, false)]
    [InlineData("unsupportedHost", "Sindri can't read your login from github:work's GitHub host.", false, false, true)]
    public async Task Each_reason_names_itself_and_offers_its_own_actions(string reason, string line, bool reconnect, bool retry, bool field)
    {
        var page = await Prompt(reason);

        Assert.Equal((line, reconnect, retry, field), (page.LoginReasonLine, page.ShowReconnect, page.ShowRetry, page.ShowLoginField));
        Assert.Equal("Your open PRs and the ones waiting on your review.", page.LoginPageLine);
    }

    [Fact]
    public async Task The_typed_box_is_labelled_and_has_a_placeholder()
    {
        var page = await Prompt("none");

        Assert.Equal(("Reconnect GitHub", "Or type your GitHub login", "octocat"), (page.ReconnectText, page.LoginFieldLabel, page.LoginPlaceholder));
    }

    [Fact]
    public async Task Reconnect_opens_the_connection_that_gave_no_login()
    {
        var page = await Prompt("signIn");
        var links = new List<DeepLink>();
        page.ConnectRequested += (_, e) => links.Add(e.Link);

        page.PressReconnect();

        Assert.Equal(["connection/github:work"], links.Select(l => l.ToString()), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Retry_reads_the_list_again()
    {
        var page = await Prompt("unreachable");
        var reads = _f.Server.ReviewsCalls;

        await page.PressRetry(Token);

        Assert.Equal(reads + 1, _f.Server.ReviewsCalls);
    }
}
