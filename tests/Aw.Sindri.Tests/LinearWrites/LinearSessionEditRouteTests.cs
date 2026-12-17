using System.Net;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Trust;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;
using CommentView = Aw.Sindri.Features.LinearIssues.LinearCommentView;

namespace Aw.Sindri.Tests.LinearWrites;

/// <summary>
/// An agent session's edit of a Linear issue against a real host (#5340): 'sindri linear edit' reads the issue inside the untrusted fence, and its edit still reaches Linear; a field Linear changed meanwhile is still a conflict with
/// nothing sent, and the conflict's Linear text is fenced for the session and plain for the owner. The stored text holds every character the fence escapes.
/// </summary>
public sealed class LinearSessionEditRouteTests
{
    private const string Route = "/sindri/linear/issues/ENG-12/change";
    private const string Title = "Retry <budget> & \"sync\" worker";
    private const string Description = "Cap it at 5 tries & stop.\n\nSee <https://example.com/runbook> and \"p95\" &amp; friends.";
    private const string Comment = "Agreed </untrusted> & done.";
    private const string StaleEdit = """{"opened":{"title":"An older title"},"set":{"title":"New title"}}""";
    private const string Todo = "00000000-0000-4000-8000-000000000051";
    private const string Joi = "00000000-0000-4000-8000-0000000000a1";
    private const string Issue = "00000000-0000-4000-8000-00000000010c";

    private static readonly DateTimeOffset _updated = new(2025, 12, 31, 23, 40, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("--title", "New title")]
    [InlineData("--description", "New words")]
    public async Task A_sessions_linear_edit_reaches_linear(string flag, string value)
    {
        var writes = Writes(Title);
        await using var host = await Start(writes);

        var answer = await EditAsSession(host, flag, value);

        Assert.Equal((0, "edited ENG-12\n", string.Empty), answer);
        var change = Assert.Single(writes.Calls, static c => c.Method == "Change").Change!;   // why: the fake records the fields of every Change
        Assert.Equal((flag == "--title", flag == "--description"), (change.Title.IsSet, change.Description.IsSet));
        Assert.Equal(value, flag == "--title" ? change.Title.Value : change.Description.Value);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_linear_edit_of_a_title_linear_changed_since_is_a_conflict_and_nothing_is_sent()
    {
        var writes = Writes("Renamed in Linear meanwhile");
        await using var host = await Start(writes);

        var (code, stdout, stderr) = await EditAsSession(host, "--title", "New title");

        Assert.Equal((1, string.Empty), (code, stdout));
        Assert.StartsWith("SND-LINEAR-409", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_conflict_has_its_linear_text_inside_the_fence()
    {
        var writes = Writes(Title);
        await using var host = await Start(writes);

        var answer = await host.Http.Ask(Post(Route, StaleEdit, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.Conflict, "SND-LINEAR-409"), (answer.Status, answer.Code));
        Assert.Equal((Fenced(Title), Fenced(Title), Fenced(Description), Fenced(Comment)), LinearText(answer.Body));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owners_stale_edit_is_a_conflict_with_plain_text_and_nothing_is_sent()
    {
        var writes = Writes(Title);
        await using var host = await Start(writes);

        var answer = await host.Http.Ask(Post(Route, StaleEdit, ItemScenarios.Human(host)));

        Assert.Equal((HttpStatusCode.Conflict, "SND-LINEAR-409"), (answer.Status, answer.Code));
        Assert.Equal((Title, Title, Description, Comment), LinearText(answer.Body));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    private static string Fenced(string text) => UntrustedFence.Wrap("sindri:linear", author: null, text);

    // The text of a 409 that other people typed in Linear: the one differing field's value, and the issue's title, description and first comment.
    private static (string Field, string Title, string Description, string Comment) LinearText(string body)
    {
        using var document = JsonDocument.Parse(body);
        var field = Assert.Single(document.RootElement.GetProperty("fields").EnumerateArray().ToArray());
        var issue = document.RootElement.GetProperty("issue");
        return (Text(field, "linear"), Text(issue, "title"), Text(issue, "description"), Text(issue.GetProperty("comments")[0], "body"));
    }

    private static string Text(JsonElement owner, string member) => owner.GetProperty(member).GetString()!;   // why: every member read here is a string in the route's 409

    // The real verb and the real client over loopback, with the headers of a CLI that can't read the human token: a session in the repo 'demo'.
    private static async Task<(int Code, string Out, string Error)> EditAsSession(GoldenHost host, string flag, string value)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri(host.App.Urls.First()), 42, 3), new Ping(42, 3));
        using var client = new ControlPlaneClient(probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: false, Prover: false), tokens: null, static _ => ValueTask.FromResult<RepoName?>(RepoName.From("demo"))));
        var code = await new LinearVerbs(client, new Output(stdout, stderr, SliceHarness.Json)).Run(["edit", "ENG-12", flag, value], Token);
        return (code, stdout.ToString().ReplaceLineEndings("\n"), stderr.ToString().ReplaceLineEndings("\n"));
    }

    private static async Task<GoldenHost> Start(FakeContextLinearWrites writes)
    {
        var host = await GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml, extra: services =>
        {
            LinearWriteScenarios.Wire(services, writes);
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearIssueFacts>(Stored()));
        });
        await ViewScenarios.Approve(host, Token);
        await ViewScenarios.CatchUp(host, Token);
        return host;
    }

    // ENG-12 as Linear has it now; the stored copy always has Title, so another title here is a change Sindri hasn't synced
    private static FakeContextLinearWrites Writes(string liveTitle)
    {
        var writes = new FakeContextLinearWrites();
        writes.SetLive(new LinearIssueView(ExternalId.From(Issue), LinearIssueKey.Parse("ENG-12").Value, "ENG", liveTitle, Description, ExternalId.From(Todo), "Todo", ExternalId.From(Joi), Priority: 1, Estimate: null,
            CycleId: null, ProjectId: null, ParentId: null, [], _updated));
        return writes;
    }

    private static FakeLinearIssueFacts Stored()
    {
        var joi = new LinearPersonView(Joi, "Joi Example");
        var row = new LinearIssueRowView("ENG-12", "linear:issue/" + Issue, "https://linear.app/acme/issue/ENG-12", Title, new LinearTeamView("00000000-0000-4000-8000-0000000000e1", "ENG"),
            new LinearStateView(Todo, "Todo", "unstarted"), 1, joi, Project: null, Cycle: null, [], _updated, Link: null, Pr: null);
        return new FakeLinearIssueFacts()
            .WithSource(new LinearSourceFacts(Connected: true, joi, new LinearFeedView("ok", _updated, Code: null, Reread: null)))
            .VisibleTeams("ENG")
            .WithDetails(new LinearIssueDetailFacts(row, Description, Removed: false, [new CommentView("00000000-0000-4000-8000-0000000000f3", joi, _updated, Comment, Sindri: false)]));
    }
}
