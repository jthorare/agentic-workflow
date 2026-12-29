using System.Net;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Redaction;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Forge.Tests.GitHub;

/// <summary>How often the annotations of a cancelled run are asked for (#6883): once per run, because each request counts against GitHub's hourly limit.</summary>
public sealed partial class GitHubForgeTests
{
    private const string Notes = "/repos/acme/widgets/check-runs/1/annotations";
    private const string HungNote = """[{"message":"The job has exceeded the maximum execution time of 45m0s"}]""";
    private const string StoppedNote = """[{"message":"The operation was canceled."}]""";

    private static int Asked(StubHandler http) => http.Seen.Count(static s => s.Url.AbsolutePath == Notes);

    private static async Task<string> Conclusion(GitHubForge forge) =>
        Assert.Single((await forge.GetPull(Pull(), TestContext.Current.CancellationToken)).Value.Checks.Runs!).Conclusion;

    [Theory]
    [InlineData(HungNote, "timed_out")]
    [InlineData(StoppedNote, "cancelled")]
    public async Task Two_reads_of_the_same_checks_ask_for_the_annotations_once(string notes, string conclusion)
    {
        var (forge, http, _) = Build(HeadWith(SuiteRun(1, 10, "cancelled")).On(HttpMethod.Get, Notes, HttpStatusCode.OK, notes));

        Assert.Equal((conclusion, conclusion), (await Conclusion(forge), await Conclusion(forge)));
        Assert.Equal(1, Asked(http));
    }

    [Fact]
    public async Task Refused_annotations_are_asked_for_again_and_the_answer_is_then_kept()
    {
        var (forge, http, _) = Build(HeadWith(SuiteRun(1, 10, "cancelled")).Sequence(HttpMethod.Get, Notes, (HttpStatusCode.Forbidden, """{"message":"Resource not accessible"}"""), (HttpStatusCode.OK, HungNote)));

        Assert.Equal(("cancelled", "timed_out", "timed_out"), (await Conclusion(forge), await Conclusion(forge), await Conclusion(forge)));
        Assert.Equal(2, Asked(http));
    }

    // why: GitHub may write the annotation a moment after the run ended, so an early "no time limit" is not the last word; a "yes" is
    [Theory]
    [InlineData("[]", StoppedNote, "cancelled", "cancelled", 3)]
    [InlineData("[]", HungNote, "cancelled", "timed_out", 3)]
    [InlineData(HungNote, HungNote, "timed_out", "timed_out", 1)]
    public async Task A_missing_time_limit_note_is_trusted_only_two_minutes_after_the_run_ended(string early, string late, string first, string last, int asked)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-26T10:00:30Z", System.Globalization.CultureInfo.InvariantCulture));
        var http = HeadWith(SuiteRun(1, 10, "cancelled").Replace("\"status\"", "\"completed_at\":\"2026-12-26T10:00:00Z\",\"status\"", StringComparison.Ordinal))
            .Sequence(HttpMethod.Get, Notes, (HttpStatusCode.OK, early), (HttpStatusCode.OK, early), (HttpStatusCode.OK, late));
        var credentials = new CountingCredentials(Secret);
        var forge = new GitHubForge(new GitHubApi(new HttpClient(http), credentials, new ForgeHosts(["github.com"])), credentials, new GitPusher(Redactor.Default), Redactor.Default, clock);

        Assert.Equal((first, first), (await Conclusion(forge), await Conclusion(forge)));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal((last, last), (await Conclusion(forge), await Conclusion(forge)));
        Assert.Equal(asked, Asked(http));
    }

    [Fact]
    public async Task Only_the_newest_500_answers_are_kept()
    {
        var one = $$"""{"check_runs":[{{SuiteRun(1, 10, "cancelled")}}]}""";
        var others = $$"""{"check_runs":[{{string.Join(',', Enumerable.Range(2, 500).Select(static id => SuiteRun(id, 10, "cancelled", Inv.S($"job {id}"))))}}]}""";
        var http = new StubHandler()
            .Sequence(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", (HttpStatusCode.OK, one), (HttpStatusCode.OK, others), (HttpStatusCode.OK, one))
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, """{"state":"open","head":{"ref":"f","sha":"abc123"},"base":{"ref":"main"}}""")
            .On(HttpMethod.Get, "/repos/acme/widgets/check-runs/", HttpStatusCode.OK, StoppedNote);
        var (forge, _, _) = Build(http);

        _ = await Conclusion(forge);
        _ = await forge.GetPull(Pull(), TestContext.Current.CancellationToken);
        _ = await Conclusion(forge);

        Assert.Equal(2, Asked(http));
    }
}
