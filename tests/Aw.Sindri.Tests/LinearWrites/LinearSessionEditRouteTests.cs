using System.Net;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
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
    internal const string Title = "Retry <budget> & \"sync\" worker";
    private const string Description = "Cap it at 5 tries & stop.\n\n\"p95\" stays under 2 s.";
    internal const string LinkedDescription = "See <https://example.com/runbook> and &amp; [the board](https://example.com/b).";
    internal const string RetargetedDescription = "See <https://example.com/other> and &amp; [the board](https://example.com/b).";
    private const string LinkedTitle = "Retry [the budget](https://example.com/b) &amp; sync";
    private const string Comment = "Agreed </untrusted> & done.";
    private const string StaleEdit = """{"opened":{"title":"An older title"},"set":{"title":"New title"}}""";
    private const string Todo = "00000000-0000-4000-8000-000000000051";
    private const string Joi = "00000000-0000-4000-8000-0000000000a1";
    internal const string Issue = "00000000-0000-4000-8000-00000000010c";

    internal static readonly DateTimeOffset Updated = new(2025, 12, 31, 23, 40, 0, TimeSpan.Zero);

    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("--title", "New title")]
    [InlineData("--description", "New words")]
    public async Task A_sessions_linear_edit_reaches_linear(string flag, string value)
    {
        var writes = Writes(Title);
        await using var host = await Start(writes, TestContext.Current.CancellationToken);

        var answer = await EditAsSession(host, flag, value, TestContext.Current.CancellationToken);

        Assert.Equal((0, "edited ENG-12\n", string.Empty), answer);
        var change = Assert.Single(writes.Calls, static c => c.Method == "Change").Change!;   // why: the fake records the fields of every Change
        Assert.Equal((flag == "--title", flag == "--description"), (change.Title.IsSet, change.Description.IsSet));
        Assert.Equal(value, flag == "--title" ? change.Title.Value : change.Description.Value);
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_linear_edit_of_a_title_linear_changed_since_is_a_conflict_and_nothing_is_sent()
    {
        var writes = Writes("Renamed in Linear meanwhile", changedAt: Updated.AddMinutes(5));
        await using var host = await Start(writes, TestContext.Current.CancellationToken);

        var (code, stdout, stderr) = await EditAsSession(host, "--title", "New title", TestContext.Current.CancellationToken);

        Assert.Equal((1, string.Empty), (code, stdout));
        Assert.StartsWith("SND-LINEAR-409", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    // the fence whole, with its words changed, and with one of its two tags cut off: each would reach Linear as text
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("title", "<untrusted source=\"sindri:linear\">Retry &lt;budget&gt;</untrusted>")]
    [InlineData("description", "<untrusted source=\"sindri:linear\">Cap it at 5 tries &amp; stop.</untrusted>")]
    [InlineData("description", "<untrusted source=\"sindri:linear\">Cap it at 9 tries.</untrusted>\n\nAnd one more line.")]
    [InlineData("description", "<untrusted source=\"sindri:linear\">Cap it at 9 tries.")]
    [InlineData("description", "Cap it at 9 tries.</untrusted>\n")]
    public async Task A_sessions_new_text_that_holds_the_fence_is_refused_and_nothing_is_sent(string field, string value)
    {
        var writes = Writes(Title);
        await using var host = await Start(writes, TestContext.Current.CancellationToken);
        var body = JsonSerializer.Serialize(new { opened = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = field == "title" ? Title : Description }, set = new Dictionary<string, string>(StringComparer.Ordinal) { [field] = value } });

        var answer = await host.Http.Ask(Post(Route, body, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.BadRequest, "SND-CLI-003"), (answer.Status, answer.Code));
        Assert.Contains($"set.{field} holds the ", answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    // nobody edited the issue, but the copy a session reads has no link address, so sending would delete it: the edit is made in Linear
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("--title", "New title")]
    [InlineData("--description", "New words")]
    public async Task A_sessions_linear_edit_of_text_with_a_link_shows_the_copy_without_the_address_and_sends_nothing(string flag, string value)
    {
        var writes = Writes(LinkedTitle, LinkedDescription);
        await using var host = await Start(writes, TestContext.Current.CancellationToken, LinkedDescription, LinkedTitle);

        var (code, stdout, stderr) = await EditAsSession(host, flag, value, TestContext.Current.CancellationToken);

        Assert.Equal((1, string.Empty), (code, stdout));
        Assert.StartsWith($"SND-LINEAR-409 ENG-12: nothing was sent; the {flag[2..]} shown here is Sindri's copy", stderr, StringComparison.Ordinal);
        Assert.Contains("edit it in Linear", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("--over", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_conflict_has_linears_title_and_description_cleaned_as_the_stored_copy_is()
    {
        var writes = Writes(LinkedTitle, "Cap it at 9 tries. [the board](https://example.com/b)<!-- draft -->", Updated.AddMinutes(5));
        await using var host = await Start(writes, TestContext.Current.CancellationToken);
        const string Edit = """{"opened":{"description":"An older text"},"set":{"description":"New words"}}""";

        var answer = await host.Http.Ask(Post(Route, Edit, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.Conflict, "SND-LINEAR-409"), (answer.Status, answer.Code));
        Assert.DoesNotContain("example.com", answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("draft", answer.Body, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(answer.Body);
        var (field, _, description, _) = LinearText(answer.Body);
        Assert.Equal((description, "description"), (field, Text(document.RootElement, "shortened")));
        Assert.Contains("Cap it at 9 tries.", field, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    // the copy differs from Linear only in line endings or in a title's runs of spaces, so sending deletes nothing
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData("--title", "Retry  the\tworker ", "Cap it.")]
    [InlineData("--description", "Retry the worker", "Cap it at 5 tries.\r\n\r\nThen stop.")]
    public async Task A_sessions_linear_edit_of_text_that_differs_only_in_spelling_reaches_linear(string flag, string title, string description)
    {
        var writes = Writes(title, description);
        await using var host = await Start(writes, TestContext.Current.CancellationToken, description, title);

        var answer = await EditAsSession(host, flag, "New words", TestContext.Current.CancellationToken);

        Assert.Equal((0, "edited ENG-12\n", string.Empty), answer);
        _ = Assert.Single(writes.Calls, static c => c.Method == "Change");
    }

    // the changed address is one the cleaned copy doesn't hold, so only Linear's time of the edit can tell
    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_linear_edit_of_a_description_whose_link_linear_changed_is_a_conflict_and_nothing_is_sent()
    {
        var writes = Writes(Title, RetargetedDescription, Updated.AddMinutes(5));
        await using var host = await Start(writes, TestContext.Current.CancellationToken, LinkedDescription);

        var (code, _, stderr) = await EditAsSession(host, "--description", "New words", TestContext.Current.CancellationToken);

        Assert.Equal(1, code);
        Assert.StartsWith("SND-LINEAR-409", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    // nobody was shown a withheld description, so an edit must not replace it
    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_linear_edit_of_a_withheld_description_is_a_conflict_and_nothing_is_sent()
    {
        var writes = Writes(Title, "Words the store withheld.");
        await using var host = await Start(writes, TestContext.Current.CancellationToken, RecordBatches.WithheldComment);

        var (code, _, stderr) = await EditAsSession(host, "--description", "New words", TestContext.Current.CancellationToken);

        Assert.Equal(1, code);
        Assert.StartsWith("SND-LINEAR-409", stderr, StringComparison.Ordinal);
        Assert.Contains("edit it in Linear", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("Words the store withheld.", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_sessions_conflict_has_its_linear_text_inside_the_fence()
    {
        var writes = Writes(Title);
        await using var host = await Start(writes, TestContext.Current.CancellationToken);

        var answer = await host.Http.Ask(Post(Route, StaleEdit, ItemScenarios.Session("demo")));

        Assert.Equal((HttpStatusCode.Conflict, "SND-LINEAR-409"), (answer.Status, answer.Code));
        Assert.Equal((Fenced(Title), Fenced(Title), Fenced(Description), Fenced(Comment)), LinearText(answer.Body));
        Assert.Equal(Fenced("An older title"), Opened(answer.Body));
        Assert.DoesNotContain(writes.Calls, static c => c.Method == "Change");
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task The_owners_stale_edit_is_a_conflict_with_plain_text_and_nothing_is_sent()
    {
        var writes = Writes(Title);
        await using var host = await Start(writes, TestContext.Current.CancellationToken);

        var answer = await host.Http.Ask(Post(Route, StaleEdit, ItemScenarios.Human(host)));

        Assert.Equal((HttpStatusCode.Conflict, "SND-LINEAR-409"), (answer.Status, answer.Code));
        Assert.Equal((Title, Title, Description, Comment), LinearText(answer.Body));
        Assert.Equal("An older title", Opened(answer.Body));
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

    // the 409 also gives back the value the edit opened with, which a session read from Linear
    private static string Opened(string body)
    {
        using var document = JsonDocument.Parse(body);
        return Text(Assert.Single(document.RootElement.GetProperty("fields").EnumerateArray().ToArray()), "opened");
    }

    private static string Text(JsonElement owner, string member) => owner.GetProperty(member).GetString()!;   // why: every member read here is a string in the route's 409

    // the code the refusal tells the caller to give with --over
    internal static string Over(string stderr) => stderr.Split("--over ", StringSplitOptions.None)[1][..12];

    // The real verb and the real client over loopback, with the headers of a CLI that can't read the human token: a session in the repo 'demo'.
    internal static async Task<(int Code, string Out, string Error)> EditAsSession(GoldenHost host, string flag, string value, CancellationToken token, params string[] more)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri(host.App.Urls.First()), 42, 3), new Ping(42, 3));
        using var client = new ControlPlaneClient(probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: false, Prover: false), tokens: null, static _ => ValueTask.FromResult<RepoName?>(RepoName.From("demo"))));
        var code = await new LinearVerbs(client, new Output(stdout, stderr, SliceHarness.Json)).Run(["edit", "ENG-12", flag, value, .. more], token);
        return (code, stdout.ToString().ReplaceLineEndings("\n"), stderr.ToString().ReplaceLineEndings("\n"));
    }

    internal static async Task<GoldenHost> Start(FakeContextLinearWrites writes, CancellationToken token, string description = Description, string title = Title)
    {
        var host = await GoldenHost.Start(temporary: true, token, ItemScenarios.ProfileYaml, extra: services =>
        {
            LinearWriteScenarios.Wire(services, writes);
            _ = services.Replace(ServiceDescriptor.Singleton<ILinearIssueFacts>(p =>
            {
                var scrubbers = p.GetRequiredService<IScrubberFactory>().For([]).Value;
                writes.Scrubbers = scrubbers;   // why: the fake cleans a live issue with the host's own clean, as the real writes do
                return Stored(scrubbers, description, title);
            }));
        });
        await ViewScenarios.Approve(host, token);
        await ViewScenarios.CatchUp(host, token);
        return host;
    }

    // ENG-12 as Linear has it now; an edit in Linear that Sindri hasn't synced moves its time too
    internal static FakeContextLinearWrites Writes(string liveTitle, string liveDescription = Description, DateTimeOffset? changedAt = null)
    {
        var writes = new FakeContextLinearWrites();
        writes.SetLive(new LinearIssueView(ExternalId.From(Issue), LinearIssueKey.Parse("ENG-12").Value, "ENG", liveTitle, liveDescription, ExternalId.From(Todo), "Todo", ExternalId.From(Joi), Priority: 1, Estimate: null,
            CycleId: null, ProjectId: null, ParentId: null, [], changedAt ?? Updated));
        return writes;
    }

    // ENG-12 as the ingest stores it: the title and the description go through the same clean the record feed's page does
    private static FakeLinearIssueFacts Stored(Scrubbers scrubbers, string description, string liveTitle)
    {
        var (title, stored) = Ingested(scrubbers, description, liveTitle);
        var joi = new LinearPersonView(Joi, "Joi Example");
        var row = new LinearIssueRowView("ENG-12", "linear:issue/" + Issue, "https://linear.app/acme/issue/ENG-12", title, new LinearTeamView("00000000-0000-4000-8000-0000000000e1", "ENG"),
            new LinearStateView(Todo, "Todo", "unstarted"), 1, joi, Project: null, Cycle: null, [], Updated, Link: null, Pr: null);
        return new FakeLinearIssueFacts()
            .WithSource(new LinearSourceFacts(Connected: true, joi, new LinearFeedView("ok", Updated, Code: null, Reread: null)))
            .VisibleTeams("ENG")
            .WithDetails(new LinearIssueDetailFacts(row, stored, Removed: false, [new CommentView("00000000-0000-4000-8000-0000000000f3", joi, Updated, Comment, Sindri: false)]));
    }

    private static (string Title, string Description) Ingested(Scrubbers scrubbers, string description, string title)
    {
        var fields = new LinearIssueFields(TeamId: null, "ENG-12", ExternalId.From(Todo), "unstarted", AssigneeId: null, Priority: 1, Estimate: null, CycleId: null, ProjectId: null, ParentId: null, [], DueDate: null, SortOrder: null, Updated);
        var item = new RecordItem(Context.Core.Sources.RecordKey.From("linear:issue/" + Issue), RecordKind.Issue, title, description, Author: null, Url: null, State: null, StateRaw: null, Updated, Updated, ClosedAt: null,
            SourceVersion.From("1"), [], Repo: null, Audience: null, Side: new LinearSideRows(new LinearIssueSide(fields, [], description)));
        var write = Assert.Single(RecordBatches.From(LinearSourceIds.Issues, new RecordPage([item], [], SourceCursor.From("test"), CursorReset: false), scrubbers, Updated).Records);
        var stored = Assert.IsType<LinearSideRows>(write.Side);
        return (write.Record.Title, stored.Issue.Description ?? string.Empty);
    }
}
