using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A question's answer shows the decisions it names: a title each, and the quote behind one on a click (#2974, slice 3).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextQuestionDecisionsTests
{
    private const string Question = "Why are tabs grouped?";
    private const string QuoteOne = "We group tabs by session.";
    private const string QuoteTwo = "Groups collapse when idle.";
    private const string FencedOne = "<untrusted source=\"map\">" + QuoteOne + "</untrusted>";
    private const string FencedTwo = "<untrusted source=\"map\">" + QuoteTwo + "</untrusted>";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer Answer() => new(HttpStatusCode.OK, new JsonObject
    {
        ["anchors"] = new JsonArray("thing:tabs"),
        ["suggestedAnchors"] = new JsonArray(),
        ["sections"] = new JsonArray(new JsonObject
        {
            ["name"] = "decisions",
            ["items"] = new JsonArray(Decision("Group tabs by session", FencedOne), Decision("Collapse idle groups", FencedTwo)),
        }),
    }.ToJsonString());

    private static JsonObject Decision(string title, string fenced) =>
        new() { ["kind"] = "decision", ["node"] = "decision:" + title, ["title"] = title, ["text"] = fenced, ["why"] = new JsonArray("decides") };

    private static (ContextPageViewModel Page, FakeClipboard Clipboard) Page()
    {
        var api = new FakeSindriApi { QueryAnswer = _ => Answer() };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var page = new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        page.AnchorText = Question;
        return (page, clipboard);
    }

    [Fact]
    public async Task An_answer_with_two_decisions_shows_two_titles()
    {
        var (page, _) = Page();

        await page.Submit(Token);

        Assert.Equal(["Group tabs by session", "Collapse idle groups"], page.AnswerDecisions.Select(d => d.Title).ToList());
        Assert.True(page.HasAnswerDecisions);
    }

    [Fact]
    public async Task The_quote_shown_after_a_click_has_no_untrusted_fence()
    {
        var (page, _) = Page();
        await page.Submit(Token);

        page.ShowQuote(page.AnswerDecisions[0]);

        Assert.Equal(QuoteOne, page.ShownQuote);
        Assert.DoesNotContain("<untrusted", page.ShownQuote, StringComparison.Ordinal);
        Assert.True(page.HasShownQuote);
    }

    [Fact]
    public async Task Copy_of_a_decision_keeps_the_fence()
    {
        var (page, clipboard) = Page();
        await page.Submit(Token);

        await page.CopyDecision(page.AnswerDecisions[1], Token);

        Assert.Equal(FencedTwo, clipboard.Text);
    }
}
