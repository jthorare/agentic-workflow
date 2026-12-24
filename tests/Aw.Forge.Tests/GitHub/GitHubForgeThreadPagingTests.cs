using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Credentials;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Kernel;
using Aw.Redaction;

namespace Aw.Forge.Tests.GitHub;

/// <summary>
/// ListThreads over a scripted GitHub (issue 5444): the thread flags are read on every page of the GraphQL connection, and a
/// read that stops part-way is an error, never a list with the unread threads guessed.
/// </summary>
[Trait("Lane", "unit")]
public sealed class GitHubForgeThreadPagingTests
{
    private static readonly ForgeRef _pull = new(ForgeKind.GitHub, "github.com", "acme", "widgets", 7);

    private static GitHubForge Build(ObserveServer server) =>
        new(new GitHubApi(new HttpClient(server), new Credentials(), new ForgeHosts(["github.com"])), new Credentials(), new GitPusher(Redactor.Default), Redactor.Default);

    private static ValueTask<Result<IReadOnlyList<ForgeThread>>> List(ObserveServer server) =>
        Build(server).ListThreads(_pull, TestContext.Current.CancellationToken);

    private static int Open(IReadOnlyList<ForgeThread> threads) => threads.Count(t => t.Kind == CommentKind.Thread && !t.Resolved);

    [Fact]
    public async Task Open_threads_past_the_100th_are_counted_and_resolved_ones_are_not()
    {
        var server = new ObserveServer { Threads = 250 };
        server.Unresolved.UnionWith(Enumerable.Range(150, 40));

        var threads = await List(server);

        Assert.True(threads.IsSuccess, threads.IsError ? threads.Error.Message : null);
        Assert.Equal(250, threads.Value.Count(t => t.Kind == CommentKind.Thread));
        Assert.Equal(40, Open(threads.Value));
        Assert.Equal(0, server.Writes);
    }

    [Fact]
    public async Task A_pull_with_exactly_one_full_page_asks_once()
    {
        var server = new ObserveServer { Threads = 100 };
        server.Unresolved.Add(99);

        var threads = await List(server);

        Assert.Equal(1, Open(threads.Value));
        Assert.Equal(1, server.Seen.Count(s => s.Url.AbsolutePath == "/graphql"));
    }

    [Theory]
    [InlineData(ObserveFault.PartialGraphQl, "AW-FORGE-007")]
    [InlineData(ObserveFault.Malformed, "AW-FORGE-007")]
    [InlineData(ObserveFault.RepeatLink, "AW-FORGE-007")]
    [InlineData(ObserveFault.BadGateway, "AW-FORGE-005")]
    [InlineData(ObserveFault.Throttle, "AW-FORGE-006")]
    [InlineData(ObserveFault.NotFound, "AW-FORGE-004")]
    public async Task A_thread_page_that_fails_after_the_first_is_an_error_not_a_short_list(ObserveFault fault, string code)
    {
        var server = new ObserveServer { Threads = 250, ThreadFault = (2, fault) };

        var threads = await List(server);

        Assert.True(threads.IsError);
        Assert.Equal(code, threads.Error.Code);
    }

    [Fact]
    public async Task A_cursor_that_never_advances_stops_at_the_repeat()
    {
        var server = new ObserveServer { Threads = 250, ThreadFault = (2, ObserveFault.RepeatLink) };

        var threads = await List(server);

        Assert.True(threads.IsError);
        Assert.Contains("cursor", threads.Error.Message, StringComparison.Ordinal);
        Assert.Equal(2, server.Seen.Count(s => s.Url.AbsolutePath == "/graphql"));
    }

    [Fact]
    public async Task A_connection_that_never_ends_stops_at_the_page_limit_with_an_error()
    {
        var server = new ObserveServer { Threads = 1, EndlessThreads = true };

        var threads = await List(server);

        Assert.True(threads.IsError);
        Assert.Equal(ForgeErrors.Rejected.Code, threads.Error.Code);
        Assert.Equal(GitHubObservation.PageLimit, server.Seen.Count(s => s.Url.AbsolutePath == "/graphql"));
    }

    [Fact]
    public async Task A_total_that_is_wrong_for_good_is_read_twice_and_the_threads_are_trusted()
    {
        var server = new ObserveServer { Threads = 250, ReportedThreads = 251 };
        server.Unresolved.UnionWith(Enumerable.Range(150, 40));

        var threads = await List(server);

        Assert.True(threads.IsSuccess, threads.IsError ? threads.Error.Message : null);
        Assert.Equal(40, Open(threads.Value));
        Assert.Equal(6, server.Seen.Count(s => s.Url.AbsolutePath == "/graphql"));
    }

    [Fact]
    public async Task Two_reads_that_disagree_with_the_total_and_each_other_are_an_error()
    {
        var server = new ObserveServer { Threads = 250, ReportedThreads = 400, ThreadsOnSecondWalk = 260 };

        var threads = await List(server);

        Assert.True(threads.IsError);
        Assert.Contains("250 of 400, then 260 of 400", threads.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_count_that_differs_once_is_read_again_and_answers()
    {
        var server = new ObserveServer { Threads = 250, ReportedThreads = 251, MismatchedWalks = 1 };
        server.Unresolved.UnionWith(Enumerable.Range(150, 40));

        var threads = await List(server);

        Assert.True(threads.IsSuccess, threads.IsError ? threads.Error.Message : null);
        Assert.Equal(40, Open(threads.Value));
    }

    [Theory]
    [InlineData("pulls/7/comments", "inline comments")]
    [InlineData("pulls/7/reviews", "reviews")]
    [InlineData("issues/7/comments", "top-level comments")]
    public async Task A_list_longer_than_the_page_limit_is_an_error(string list, string named)
    {
        var server = new ObserveServer { Threads = 1, FillerPages = 200, FillerList = list };

        var threads = await List(server);

        Assert.True(threads.IsError);
        Assert.Contains(named, threads.Error.Message, StringComparison.Ordinal);
    }

    private sealed class Credentials : ICredentialSource
    {
        public ValueTask<Result<string>> Token(string host, bool refresh, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success("sekret-value-0001"));
    }
}
