using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>The issue sheet draws served text plain (#5376): its Labels field, each name on its own, and the words of a refused save.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearSheetServedTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_labels_field_cleans_each_name_so_one_cannot_swallow_the_next()
    {
        var f = new LinearIssueSheetFixture();
        var issue = LinearIssueSheetFixture.Golden("full");
        issue["labels"]![0]!["name"] = "bug\u001B]0;";
        issue["labels"]![1]!["name"] = "a\u202Epi";
        f.Server.LinearIssueAnswer = LinearIssueSheetFixture.Served(issue);

        var sheet = await f.Opened("ENG-12", Token);

        Assert.Contains("Labels: bug, api", sheet.Fields.Select(x => x.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refused_saves_own_words_are_drawn_plain()
    {
        var f = new LinearIssueEditFixture();
        var sheet = await f.Opened(Token);
        f.Server.QueueLinearChange(RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-LINEAR-006", "Not\u202E one\u001B[31m of them\u0007"));
        f.Pick("Priority", "High");

        await sheet.Save(Token);

        Assert.Equal("Not one of them", sheet.ErrorBanner);
    }
}
