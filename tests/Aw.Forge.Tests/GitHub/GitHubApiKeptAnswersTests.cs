using System.Globalization;
using System.Net;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Credentials;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Kernel;
using Aw.Redaction;
using Xunit.Sdk;

namespace Aw.Forge.Tests.GitHub;

/// <summary>GitHub doesn't count a 304 (#7044): a read sends the ETag of the answer it holds and uses that answer only when GitHub says it still holds.</summary>
[Trait("Lane", "unit")]
public sealed class GitHubApiKeptAnswersTests
{
    private const string Path = "/repos/acme/widgets/pulls/7";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static GitHubApi Api(HttpMessageHandler http, SignIn? signIn = null) =>
        new(new HttpClient(http), signIn ?? new SignIn(), new ForgeHosts(["github.com"]));

    private static ValueTask<Result<GitHubReply>> Get(GitHubApi api, string path = Path) => api.Call("github.com", HttpMethod.Get, path, body: null, Ct);

    [Fact]
    public async Task An_unchanged_answer_is_asked_for_by_its_etag_and_read_from_the_kept_one()
    {
        var http = new EtagHandler(new StubHandler().On(HttpMethod.Get, Path, HttpStatusCode.OK, "{\"title\":\"one\"}"));
        var api = Api(http);

        _ = await Get(api);
        var second = await Get(api);

        Assert.Equal((200, "one"), (second.Value.Status, second.Value.Body.Str("title")));
        Assert.Equal([(false, HttpStatusCode.OK), (true, HttpStatusCode.NotModified)], http.Answers.Select(static a => (a.Conditional, a.Status)));
    }

    [Fact]
    public async Task A_changed_answer_is_shown_at_once_and_kept_in_turn()
    {
        var http = new EtagHandler(new StubHandler().Sequence(HttpMethod.Get, Path, (HttpStatusCode.OK, "{\"title\":\"one\"}"), (HttpStatusCode.OK, "{\"title\":\"two\"}")));
        var api = Api(http);

        _ = await Get(api);
        var changed = await Get(api);
        var again = await Get(api);

        Assert.Equal(("two", "two"), (changed.Value.Body.Str("title"), again.Value.Body.Str("title")));
        Assert.Equal(2, http.Counted);
    }

    [Fact]
    public async Task Another_sign_in_never_uses_a_kept_answer_not_even_after_the_first_comes_back()
    {
        var http = new EtagHandler(new StubHandler().On(HttpMethod.Get, Path, HttpStatusCode.OK, "{\"title\":\"one\"}"));
        var signIn = new SignIn();
        var api = Api(http, signIn);

        _ = await Get(api);
        signIn.Value = "second";
        _ = await Get(api);
        signIn.Value = "first";
        _ = await Get(api);

        Assert.All(http.Answers, static a => Assert.False(a.Conditional));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task An_error_is_never_answered_from_the_kept_one(HttpStatusCode status)
    {
        var http = new EtagHandler(new StubHandler().Sequence(HttpMethod.Get, Path, (HttpStatusCode.OK, "{\"title\":\"one\"}"), (status, "{\"message\":\"no\"}")));
        var api = Api(http);

        _ = await Get(api);
        var failed = await Get(api);

        Assert.False(failed.IsSuccess && failed.Value.Ok);
        Assert.True(http.Answers[1].Conditional);
    }

    [Fact]
    public async Task An_answer_that_was_refused_since_is_forgotten()
    {
        var http = new EtagHandler(new StubHandler().Sequence(HttpMethod.Get, Path, (HttpStatusCode.OK, "{}"), (HttpStatusCode.NotFound, "{}"), (HttpStatusCode.OK, "{}")));
        var api = Api(http);

        _ = await Get(api);
        _ = await Get(api);
        _ = await Get(api);

        Assert.False(http.Answers[2].Conditional);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{\"message\":\"You have exceeded a secondary rate limit\"}")]
    [InlineData(HttpStatusCode.TooManyRequests, "{}")]
    [InlineData(HttpStatusCode.BadGateway, "{}")]
    public async Task A_rate_limit_or_an_outage_leaves_the_kept_answer_for_the_next_read(HttpStatusCode status, string body)
    {
        var http = new EtagHandler(new StubHandler().Sequence(HttpMethod.Get, Path, (HttpStatusCode.OK, "{}"), (status, body), (HttpStatusCode.OK, "{}")));
        var api = Api(http);

        _ = await Get(api);
        Assert.True((await Get(api)).IsError);
        _ = await Get(api);

        Assert.Equal(HttpStatusCode.NotModified, http.Answers[2].Status);
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_is_not_kept_and_the_next_read_asks_for_all_of_it()
    {
        var http = new EtagHandler(new StubHandler().On(HttpMethod.Get, Path, HttpStatusCode.OK, "{"));
        var api = Api(http);

        _ = await Get(api);
        _ = await Get(api);

        Assert.Equal([(false, HttpStatusCode.OK), (false, HttpStatusCode.OK)], http.Answers.Select(static a => (a.Conditional, a.Status)));
    }

    [Fact]
    public async Task A_write_and_a_query_send_no_etag_and_keep_nothing()
    {
        var http = new EtagHandler(new StubHandler()
            .On(HttpMethod.Get, Path, HttpStatusCode.OK, "{\"title\":\"one\"}")
            .On(HttpMethod.Patch, Path, HttpStatusCode.OK, "{\"title\":\"written\"}", ("ETag", "\"w\""))
            .On(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "{}", ("ETag", "\"q\"")));
        var api = Api(http);

        _ = await Get(api);
        for (var i = 0; i < 2; i++)
        {
            _ = await api.Call("github.com", HttpMethod.Patch, Path, "{}"u8.ToArray(), Ct);
            _ = await api.Query("github.com", "{}"u8.ToArray(), Ct);
        }

        var read = await Get(api);

        Assert.All(http.Answers.Skip(1).SkipLast(1), static a => Assert.False(a.Conditional));
        Assert.Equal("one", read.Value.Body.Str("title"));
    }

    [Fact]
    public async Task A_raw_file_and_the_json_of_the_same_address_are_kept_apart()
    {
        var http = new EtagHandler(new StubHandler().OnRaw(HttpMethod.Get, Path, "text"u8.ToArray()));
        var api = Api(http);

        _ = await api.CallRaw("github.com", Path, Ct);
        var raw = await api.CallRaw("github.com", Path, Ct);
        _ = await Get(api);

        Assert.Equal("text"u8.ToArray(), raw.Value.Raw);
        Assert.Equal([false, true, false], http.Answers.Select(static a => a.Conditional));
    }

    [Fact]
    public async Task A_kept_page_still_leads_to_the_next_one()
    {
        var link = ("Link", $"<https://api.github.com{Path}/files?per_page=100&page=2>; rel=\"next\"");
        var http = new EtagHandler(new StubHandler()
            .On(HttpMethod.Get, Path + "/files?per_page=100&page=2", HttpStatusCode.OK, "[{\"n\":2}]")
            .On(HttpMethod.Get, Path + "/files", HttpStatusCode.OK, "[{\"n\":1}]", link));
        var api = Api(http);

        _ = await api.All("github.com", Path + "/files", Ct);
        var second = await api.All("github.com", Path + "/files", Ct);

        Assert.Equal([1L, 2L], second.Value.Select(static i => i.Long("n")));
        Assert.Equal(2, http.Counted);
    }

    // why: the ETag is made from the body, and a 101st item changes only the Link header of a full first page
    [Fact]
    public async Task A_full_last_page_is_read_again_so_the_next_item_is_not_missed()
    {
        var full = "[" + string.Join(',', Enumerable.Repeat("{}", 100)) + "]";
        var http = new EtagHandler(new StubHandler().On(HttpMethod.Get, Path + "/files", HttpStatusCode.OK, full));
        var api = Api(http);

        _ = await api.All("github.com", Path + "/files", Ct);
        _ = await api.All("github.com", Path + "/files", Ct);

        Assert.False(http.Answers[1].Conditional);
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(150, 1)]
    [InlineData(150, 60)]
    [InlineData(199, 2)]
    [InlineData(250, 0)]
    [InlineData(150, -1)]
    [InlineData(101, -1)]
    [InlineData(250, -120)]
    public async Task A_list_that_changed_between_two_reads_never_mixes_old_and_new_pages(int before, int change)
    {
        var server = new ListServer { Items = [.. Enumerable.Range(1000, before)] };
        var api = Api(new EtagHandler(server));

        _ = await api.All("github.com", Path + "/files", Ct);
        server.Items = change >= 0 ? [.. Enumerable.Range(1, change), .. server.Items] : [.. server.Items.Skip(-change)];
        var atTheFront = await api.All("github.com", Path + "/files", Ct);
        server.Items = change >= 0 ? [.. server.Items, .. Enumerable.Range(5000, change)] : [.. server.Items.SkipLast(1)];
        var atTheEnd = await api.All("github.com", Path + "/files", Ct);

        Assert.Equal(before + change, atTheFront.Value.Count);
        Assert.Equal(server.Items, atTheEnd.Value.Select(static i => (int)i.Long("n")));
    }

    [Fact]
    public async Task What_decides_an_act_is_read_in_full()
    {
        var pull = new ForgeRef(ForgeKind.GitHub, "github.com", "acme", "widgets", 7);
        var http = new EtagHandler(new StubHandler()
            .On(HttpMethod.Get, Path + "/reviews", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, Path + "/comments", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, "/repos/acme/widgets/issues/7/comments", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/", HttpStatusCode.OK, "{\"check_runs\":[],\"statuses\":[]}")
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls?", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, Path, HttpStatusCode.OK, "{\"state\":\"open\",\"head\":{\"sha\":\"abc\"}}")
            .On(HttpMethod.Post, "/", HttpStatusCode.Created, "{}"));
        var signIn = new SignIn();
        var forge = new GitHubForge(Api(http, signIn), signIn, new GitPusher(Redactor.Default), Redactor.Default);
        Good(await forge.GetPull(pull, Ct));
        _ = await forge.ListThreads(pull, Ct);
        var polled = http.Answers.Count;

        Good(await forge.SubmitReview(new SubmitReviewRequest(pull, "abc", ReviewVerdict.Comment, "text", [], "sindri:review:1"), Ct));
        Good(await forge.Reply(new ReplyRequest(pull, "pull", "text", "sindri:reply:1"), Ct));
        Good(await forge.FindPull(new FindPullQuery(new ForgeRepo("github.com", "acme", "widgets"), "feat", Author: null, Marker: null), Ct));
        Good(await forge.FindPull(new FindPullQuery(new ForgeRepo("github.com", "acme", "widgets"), "feat", Author: null, Marker: null), Ct));
        Good(await forge.RerunChecks(pull, "abc", Ct));
        _ = await forge.Observe(pull, Ct);

        Assert.All(http.Answers.Skip(polled), static a => Assert.False(a.Conditional, a.PathAndQuery));
        Assert.True(http.Answers.Count > polled + 10);
    }

    [Fact]
    public async Task Fifty_cards_and_ten_open_pull_requests_cost_no_counted_request_while_nothing_changes()
    {
        var github = new StubHandler();
        for (var number = 1; number <= 50; number++)
        {
            var sha = number.ToString("x40", CultureInfo.InvariantCulture);
            var state = number <= 10 ? "open" : "closed";
            var pull = $"/repos/acme/widgets/pulls/{number.ToString(CultureInfo.InvariantCulture)}";
            _ = github
                .On(HttpMethod.Get, pull + "/reviews", HttpStatusCode.OK, "[]")
                .On(HttpMethod.Get, pull + "/files", HttpStatusCode.OK, "[{\"filename\":\"a.cs\"}]")
                .On(HttpMethod.Get, $"/repos/acme/widgets/commits/{sha}/check-runs", HttpStatusCode.OK, "{\"total_count\":1,\"check_runs\":[{\"id\":1,\"name\":\"build\",\"status\":\"in_progress\"}]}")
                .On(HttpMethod.Get, $"/repos/acme/widgets/commits/{sha}/status", HttpStatusCode.OK, "{\"statuses\":[]}")
                .Exactly(HttpMethod.Get, pull, $"{{\"state\":\"{state}\",\"head\":{{\"sha\":\"{sha}\"}}}}");
        }

        var http = new EtagHandler(github);
        var signIn = new SignIn();
        var forge = new GitHubForge(Api(http, signIn), signIn, new GitPusher(Redactor.Default), Redactor.Default);

        await Round(forge);
        var first = http.Counted;
        await Round(forge);

        Assert.Equal((90, 180, 90), (first, http.Answers.Count, http.Counted));
    }

    // One pass of the Reviews list over the open pull requests, and one of the board over the pull requests of the other cards.
    private static async Task Round(GitHubForge forge)
    {
        for (var number = 1; number <= 50; number++)
        {
            var pull = new ForgeRef(ForgeKind.GitHub, "github.com", "acme", "widgets", number);
            if (number <= 10)
            {
                Good(await forge.GetPull(pull, Ct));
                Good(await forge.Files(pull, Ct));
            }
            else
            {
                Good(await forge.GetPullEnd(pull, Ct));
            }
        }
    }

    private static void Good<T>(Result<T> result)
    {
        if (result.IsError)
        {
            throw new XunitException(result.Error.Message);
        }
    }

    // a list endpoint, 100 items a page, with GitHub's Link header
    private sealed class ListServer : HttpMessageHandler
    {
        internal IReadOnlyList<int> Items { get; set; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            var at = url.IndexOf("&page=", StringComparison.Ordinal);
            var page = at < 0 ? 1 : int.Parse(url[(at + 6)..], CultureInfo.InvariantCulture);
            var items = Items.Skip((page - 1) * 100).Take(100).Select(static n => string.Create(CultureInfo.InvariantCulture, $"{{\"n\":{n}}}"));
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[{string.Join(',', items)}]", System.Text.Encoding.UTF8, "application/json") };
            if (Items.Count > page * 100)
            {
                response.Headers.Add("Link", string.Create(CultureInfo.InvariantCulture, $"<{(at < 0 ? url : url[..at])}&page={page + 1}>; rel=\"next\""));
            }

            return Task.FromResult(response);
        }
    }

    private sealed class SignIn : ICredentialSource
    {
        internal string Value { get; set; } = "first";

        public ValueTask<Result<string>> Token(string host, bool refresh, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Value));
    }
}
