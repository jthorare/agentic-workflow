using System.Text.Json;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ReviewListFacts;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Connections;
using Aw.Sindri.Tests.Views;
using Aw.Sindri.Tests.Workflow.Blocks.Input;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The repos the board and Reviews offer to read: a board names it, the profile has it, GitHub is connected, and 'context.sources.github.repos' doesn't hold it.</summary>
[Lane(TestLane.Unit)]
public sealed class UnreadPullReposTests
{
    private readonly ViewsHarness _v = new();
    private readonly InMemoryConnectionStore _connections = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<IReadOnlyList<string>> Unread(string? context = null)
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/work/app"), new RepoEntry("web", "/work/web")],
            Context: context is null ? null : JsonDocument.Parse(context).RootElement.Clone());
        _ = await _v.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        using var caller = _v.Slice.Callers.EnterService("reviews-test");
        var facts = new ContextReviewFacts(_v.Slice.Profiles, _v.Slice.Callers, EngineProxy.Of(new NotSynced()), new ContextLibraryState(FakeContextEngine.Instance, new LibraryHost { Home = "/home/x", StateDefault = "/home/x/state" }), _connections, _v.Views);
        var read = await facts.Read(Token);
        Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
        return read.Value.Unread;
    }

    private async Task Boards(params (string Id, string? Repo, bool Archived)[] boards)
    {
        foreach (var (id, repo, archived) in boards)
        {
            var board = BoardId.From(id);
            await _v.Fold(EventTypes.BoardCreated, new BoardCreated(board, id, ["Backlog"], repo));
            if (archived)
            {
                await _v.Fold(EventTypes.BoardArchived, new BoardArchived(board));
            }
        }
    }

    private async Task Connect() => _ = await _connections.Upsert(GhRows.Row(), Token);

    [Fact]
    public async Task A_boards_repo_is_offered_once_GitHub_is_connected()
    {
        await Boards(("b1", "acme/app", false), ("b2", "Acme/App", false), ("b3", "acme/web", true), ("b4", "acme/other", false), ("b5", null, false));

        Assert.Empty(await Unread());

        await Connect();
        Assert.Equal(["acme/app"], await Unread(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_repo_that_is_read_is_not_offered()
    {
        await Boards(("b1", "acme/app", false), ("b2", "acme/web", false));
        await Connect();

        Assert.Equal(["acme/web"], await Unread("""{"sources":{"github":{"repos":["Acme/App"]}}}"""), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_connection_that_needs_signing_in_again_offers_nothing()
    {
        await Boards(("b1", "acme/app", false));
        _ = await _connections.Upsert(GhRows.Row() with { Status = ConnectionStatus.Error }, Token);

        Assert.Empty(await Unread());
    }

    [Theory]
    [InlineData("acme/app", true)]
    [InlineData("my_group/app", false)]
    [InlineData("my.org/app", false)]
    [InlineData("-acme/app", false)]
    [InlineData("acme\n/app", false)]
    public void Only_a_name_the_profile_reader_takes_is_offered(string repo, bool offered) => Assert.Equal(offered, UnreadPullRepos.InProfile(repo, ["app"]));

    // An index with no source: Sindri has read nothing from GitHub yet.
    private sealed class NotSynced : IIndexSync
    {
        public ValueTask<Result<IReadOnlyList<SourceProgress>>> Progress(ContextScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<IReadOnlyList<SourceProgress>>([]));

        public ValueTask<Result<SyncReport>> Tick(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<SyncReport>> Tick(ContextScope scope, SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<DecisionReport>> Decide(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ConceptStatus>> ConceptStatus(ContextScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<SourceCounts>> Counts(SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<int>> Purge(SourceId source, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
