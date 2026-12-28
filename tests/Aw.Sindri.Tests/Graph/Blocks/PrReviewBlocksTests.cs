using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Issue 6774, F7: the two blocks of the review tool.</summary>
[Lane(TestLane.Unit)]
public sealed class PrReviewBlocksTests
{
    private const string Finding = """{"path":"src/a.cs","line":3,"severity":"issue","text":"reads hunter2"}""";

    private readonly FakePullRequests _pulls = new(["github.com"]);

    private readonly FakePull _pull;

    public PrReviewBlocksTests()
    {
        _pull = _pulls.Add(new PullRepo("github.com", "acme", "app"), 1, "feat/x", "sha1");
    }

    private async Task<Result<BlockResult>> Report(string? verdict, string findings, string unread = "[]", int unlisted = 0, int diffSize = 500, int diffCap = 1000, string files = """["src/a.cs","src/b.cs"]""", string? reasons = null)
    {
        var reviewer = new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["review.verdict"] = verdict, ["review.findings"] = JsonNode.Parse(findings) };
        if (reasons is not null)
        {
            reviewer["review.reasons"] = JsonNode.Parse(reasons);
        }
        var config = new JsonObject
        {
            ["pull"] = "https://github.com/acme/app/pull/1",
            ["head"] = "sha1",
            ["files"] = JsonNode.Parse(files),
            ["unlisted"] = unlisted,
            ["unread"] = JsonNode.Parse(unread),
            ["diffSize"] = diffSize,
            ["diffCap"] = diffCap,
            ["reviewer"] = "review",
        };
        var context = BlockFakes.Context(config) with { Resolve = static _ => null, Peek = reference => reviewer.GetValueOrDefault(reference) };
        return await new PrReviewReportBlock(_pulls, new Mask()).Execute(context, TestContext.Current.CancellationToken);
    }

    private static JsonObject ResultOf(Result<BlockResult> done) => Assert.IsType<JsonObject>(done.Value.Outputs["result"]);

    [Fact]
    public async Task A_review_answers_the_verdict_and_findings_of_the_head_it_read()
    {
        var result = ResultOf(await Report("needsChanges", "[" + Finding + "]"));

        Assert.Equal(("https://github.com/acme/app/pull/1", "sha1", false, "needsChanges", 0),
            (result["pull"]!.GetValue<string>(), result["head"]!.GetValue<string>(), result["moved"]!.GetValue<bool>(), result["verdict"]!.GetValue<string>(), result["more"]!.GetValue<int>()));
        Assert.Equal("""{"path":"src/a.cs","line":3,"severity":"issue","text":"reads ***"}""", Assert.Single(result["findings"]!.AsArray())!.ToJsonString());
    }

    [Fact]
    public async Task A_suggested_comment_comes_back_redacted_beside_the_text()
    {
        var result = ResultOf(await Report("needsChanges", """[{"path":"src/a.cs","line":3,"severity":"issue","text":"t","comment":"Please drop hunter2 here."}]"""));

        Assert.Equal("""{"path":"src/a.cs","line":3,"severity":"issue","text":"t","comment":"Please drop *** here."}""", Assert.Single(result["findings"]!.AsArray())!.ToJsonString());
    }

    [Fact]
    public async Task A_long_suggested_comment_is_redacted_and_then_cut_like_the_text()
    {
        var result = ResultOf(await Report("needsChanges", $$"""[{"text":"t","comment":"{{new string('x', 997)}}hunter2{{new string('y', 100)}}"}]"""));

        Assert.Equal(new string('x', 997) + "***...", Assert.Single(result["findings"]!.AsArray())!["comment"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("")]
    [InlineData(""","comment":null""")]
    [InlineData(""","comment":""  """)]
    [InlineData(""","comment":7""")]
    [InlineData(""","comment":{"text":"c"}""")]
    public async Task A_finding_without_a_comment_in_words_has_no_comment_field(string comment)
    {
        var result = ResultOf(await Report("needsChanges", "[{\"text\":\"t\"" + comment + "}]"));

        Assert.Equal("""{"path":null,"line":null,"severity":"issue","text":"t"}""", Assert.Single(result["findings"]!.AsArray())!.ToJsonString());
    }

    [Fact]
    public async Task Comments_that_do_not_fit_are_left_out_from_the_last_finding_on_and_the_result_says_so()
    {
        var result = ResultOf(await Report("needsChanges", Full(new string('x', 1000), new string('é', 1000))));

        var findings = result["findings"]!.AsArray();
        Assert.Equal(("needsChanges", 30, 0), (result["verdict"]!.GetValue<string>(), findings.Count, result["more"]!.GetValue<int>()));
        Assert.All(findings, static f => Assert.Equal(1000, f!["text"]!.GetValue<string>().Length));
        var kept = findings.TakeWhile(static f => f!["comment"] is not null).Count();
        Assert.InRange(kept, 1, 29);
        Assert.All(findings.Skip(kept), static f => Assert.Null(f!["comment"]));
        Assert.Equal(30 - kept, result["commentsLeftOut"]!.GetValue<int>());
        Assert.InRange(Stored(result), 1, NodeRunLimits.PayloadBytes);
    }

    [Fact]
    public async Task Texts_that_need_more_bytes_than_fit_are_shortened_so_that_every_finding_arrives()
    {
        var result = ResultOf(await Report("needsChanges", Full(new string('é', 1000), new string('é', 1000))));

        Assert.Equal((30, 0, 30), (result["findings"]!.AsArray().Count, result["more"]!.GetValue<int>(), result["commentsLeftOut"]!.GetValue<int>()));
        Assert.All(result["findings"]!.AsArray(), static f => Assert.EndsWith("...", f!["text"]!.GetValue<string>(), StringComparison.Ordinal));
        Assert.InRange(Stored(result), 1, NodeRunLimits.PayloadBytes);
    }

    [Fact]
    public async Task Findings_that_still_do_not_fit_beside_many_unread_files_are_counted_in_more()
    {
        var files = new JsonArray([.. Enumerable.Range(0, 200).Select(static i => (JsonNode)string.Create(CultureInfo.InvariantCulture, $"src/{new string('p', 240)}{i}.cs"))]).ToJsonString();

        var result = ResultOf(await Report("needsChanges", Full(new string('é', 1000), "c"), unread: files, files: files));

        var listed = result["findings"]!.AsArray().Count;
        Assert.InRange(listed, 1, 29);
        Assert.Equal(("needsChanges", 30 - listed, 200), (result["verdict"]!.GetValue<string>(), result["more"]!.GetValue<int>(), result["unread"]!.AsArray().Count));
        Assert.InRange(Stored(result), 1, NodeRunLimits.PayloadBytes);
    }

    [Fact]
    public async Task The_named_place_counts_toward_the_cap_and_stays_on_every_finding_that_is_kept()
    {
        var named = new string('é', 300);
        var reported = "[" + string.Join(',', Enumerable.Repeat($$"""{"severity":"issue","path":"{{named}}","line":7,"text":"{{new string('é', 1000)}}"}""", 30)) + "]";

        var result = ResultOf(await Report("needsChanges", reported));

        var findings = result["findings"]!.AsArray();
        Assert.InRange(findings.Count, 1, 29);
        Assert.Equal(30 - findings.Count, result["more"]!.GetValue<int>());
        Assert.All(findings, f => Assert.Equal((named, 7), (f!["namedPath"]!.GetValue<string>(), f["namedLine"]!.GetValue<int>())));
        Assert.InRange(Stored(result), 1, NodeRunLimits.PayloadBytes);
    }

    private static string Full(string text, string comment) =>
        "[" + string.Join(',', Enumerable.Repeat($$"""{"severity":"issue","text":"{{text}}","comment":"{{comment}}"}""", 30)) + "]";

    // why: what the 64 KB cap counts: the bytes of the run's result as GraphResultOutputs writes it, keyed by the step
    private static int Stored(JsonObject result) =>
        Encoding.UTF8.GetByteCount(new JsonObject { ["report"] = new JsonObject { ["result"] = result.DeepClone() } }.ToJsonString());

    [Fact]
    public async Task A_pass_on_a_pull_request_that_changes_no_file_is_no_pass()
    {
        var result = ResultOf(await Report("pass", "[]", files: "[]"));

        Assert.Equal("couldNotTell", result["verdict"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_head_that_moved_during_the_review_is_said()
    {
        _pull.HeadSha = "sha2";

        var result = ResultOf(await Report("pass", "[]"));

        Assert.Equal(("sha1", "sha2", true), (result["head"]!.GetValue<string>(), result["newHead"]!.GetValue<string>(), result["moved"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Findings_in_another_shape_are_made_into_the_one_shape_or_dropped()
    {
        var result = ResultOf(await Report("needsChanges", """["prose",{"text":"no place","severity":"Critical","extra":1},{"path":"a","line":"7"}]"""));

        var only = Assert.Single(result["findings"]!.AsArray());
        Assert.Equal("""{"path":null,"line":null,"severity":"issue","text":"no place"}""", only!.ToJsonString());
    }

    [Fact]
    public async Task At_most_30_findings_come_back_with_long_text_cut_and_blocking_ones_first()
    {
        var many = Enumerable.Range(1, 40).Select(static i => string.Create(CultureInfo.InvariantCulture, $$"""{"severity":"suggestion","text":"s{{i}}"}"""))
            .Append($$"""{"severity":"blocking","text":"{{new string('x', 5000)}}"}""");

        var result = ResultOf(await Report("needsChanges", "[" + string.Join(',', many) + "]"));

        Assert.Equal((30, 11), (result["findings"]!.AsArray().Count, result["more"]!.GetValue<int>()));
        var first = result["findings"]![0]!;
        Assert.Equal("blocking", first["severity"]!.GetValue<string>());
        Assert.True(first["text"]!.GetValue<string>().Length < 1100);
    }

    [Theory]
    [InlineData(null, "[]", 0, "couldNotTell")]
    [InlineData("looks fine to me", "[]", 0, "couldNotTell")]
    [InlineData("pass", """["src/b.cs"]""", 0, "couldNotTell")]
    [InlineData("pass", "[]", 2, "couldNotTell")]
    [InlineData("needsChanges", """["src/b.cs"]""", 0, "needsChanges")]
    [InlineData("pass", "[]", 0, "pass")]
    public async Task Something_not_read_is_never_a_pass(string? said, string unread, int unlisted, string verdict)
    {
        var result = ResultOf(await Report(said, "[]", unread, unlisted));

        Assert.Equal(verdict, result["verdict"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_diff_that_is_too_big_says_how_big_and_what_fits_and_names_the_files()
    {
        var result = ResultOf(await Report("pass", "[]", """["src/b.cs"]""", diffSize: 182_000, diffCap: 55_000));

        Assert.Equal("""["src/b.cs"]""", result["unread"]!.ToJsonString());
        Assert.Contains("182000 characters of it and at most 55000 fit", result["reason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/made-up.cs", "[]")]
    [InlineData("src/b.cs", """["src/b.cs"]""")]
    public async Task A_path_that_was_not_in_the_diff_is_kept_only_as_the_named_place(string path, string unread)
    {
        var result = ResultOf(await Report("needsChanges", $$"""[{"path":"{{path}}","line":3,"text":"t"}]""", unread));

        // 'path' and 'line' stay null: what may be drawn or posted on a line. The named place is for a person to read.
        Assert.Equal($$"""{"path":null,"line":null,"severity":"issue","text":"t","namedPath":"{{path}}","namedLine":3}""", Assert.Single(result["findings"]!.AsArray())!.ToJsonString());
    }

    [Fact]
    public async Task A_pass_with_a_blocking_finding_needs_changes()
    {
        var result = ResultOf(await Report("pass", """[{"severity":"blocking","text":"t"}]"""));

        Assert.Equal("needsChanges", result["verdict"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_step_that_gave_no_answer_leaves_every_file_unread()
    {
        var result = ResultOf(await Report(verdict: null, "[]"));

        Assert.Equal("""["src/a.cs","src/b.cs"]""", result["unread"]!.ToJsonString());
    }

    [Theory]
    [InlineData("acme/app#1", "https://github.com/acme/app/pull/1")]
    [InlineData(null, null)]
    public async Task The_head_block_asks_for_the_pull_request_that_is_named_or_for_the_cards(string? named, string? asked)
    {
        var port = new FixedCheckout(new PullCheckout("https://github.com/acme/app/pull/1", "app", "sha1", "main", "t", "d", ["src/a.cs"], 0, "the diff", [], 8, 1000));
        var config = new JsonObject();
        if (named is not null)
        {
            config["pull"] = named;
        }

        var done = await new PrHeadBlock(port).Execute(BlockFakes.Context(config) with { Resolve = static _ => null }, TestContext.Current.CancellationToken);

        Assert.Equal(asked, port.Asked);
        Assert.Equal("the diff", done.Value.Outputs["diff"]!.GetValue<string>());
        Assert.Equal(("app", "sha1", "main"), (done.Value.Outputs["repo"]!.GetValue<string>(), done.Value.Outputs["head"]!.GetValue<string>(), done.Value.Outputs["base"]!.GetValue<string>()));
    }

    [Fact]
    public async Task A_reason_for_a_shown_file_comes_back_redacted()
    {
        var result = ResultOf(await Report("pass", "[]", reasons: """[{"path":"src/a.cs","why":"Uses hunter2 token"},{"path":"src/other.cs","why":"Not in files"}]"""));

        Assert.Equal("""{"path":"src/a.cs","why":"Uses *** token"}""", Assert.Single(result["reasons"]!.AsArray())!.ToJsonString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(""" "text" """)]
    public async Task A_review_without_reasons_has_no_reasons_field(string? reasons)
    {
        var result = ResultOf(await Report("pass", "[]", reasons: reasons));

        Assert.False(result.ContainsKey("reasons"));
    }

    [Fact]
    public async Task Reasons_go_before_comments_when_the_result_is_too_big()
    {
        var files = new JsonArray([.. Enumerable.Range(0, 60).Select(i => (JsonNode)$"src/file{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}.cs")]);
        var reasons = new JsonArray([.. Enumerable.Range(0, 60).Select(i => (JsonNode)new JsonObject { ["path"] = $"src/file{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}.cs", ["why"] = new string('r', 180) })]);
        var findings = Full(new string('x', 1000), new string('é', 1000));
        var withoutReasons = ResultOf(await Report("needsChanges", findings, files: files.ToJsonString()));
        var result = ResultOf(await Report("needsChanges", findings, files: files.ToJsonString(), reasons: reasons.ToJsonString()));

        Assert.Equal(withoutReasons["commentsLeftOut"]!.GetValue<int>(), result["commentsLeftOut"]!.GetValue<int>());
        Assert.InRange(result["reasons"]?.AsArray().Count ?? 0, 0, 59);
        Assert.InRange(Stored(result), 1, NodeRunLimits.PayloadBytes);
    }

    private sealed class Mask : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("hunter2", "***", StringComparison.Ordinal);
    }

    private sealed class FixedCheckout(PullCheckout answer) : IPullCheckoutPort
    {
        internal string? Asked { get; private set; }

        public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken)
        {
            Asked = pull;
            return ValueTask.FromResult<Result<PullCheckout>>(answer);
        }

        public ValueTask<Result<PullCheckout>> Look(string? pull, WorkflowRunId run, CancellationToken cancellationToken) => Fetch(pull, run, cancellationToken);
    }
}
