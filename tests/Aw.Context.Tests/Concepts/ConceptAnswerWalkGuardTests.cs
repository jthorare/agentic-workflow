using Aw.Context.Core.Concepts;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Overrides;
using Aw.Context.Testing.Map;
using Aw.Context.Tests.Map;
using Aw.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Context.Tests.Concepts;

/// <summary>Issue 3676: once a map is published its concepts and glossary answers are kept, so a read never loads the map's graph again.</summary>
[Trait("Lane", "unit")]
public sealed class ConceptAnswerWalkGuardTests : IDisposable
{
    private readonly CountingGraphStore _counting = new();
    private readonly MapWorld _world;

    public ConceptAnswerWalkGuardTests()
    {
        _world = new MapWorld(configure: services => _ = services.AddSingleton<IGraphStore>(_counting));
        _counting.Inner = _world.Store;
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task Reads_after_the_publish_fill_never_load_the_map()
    {
        _ = await _world.ImportFixture();
        var loadedByPublish = _counting.Loads;
        Assert.True(loadedByPublish > 0, "the publish fill should have walked the map to build the answers");
        var answers = _world.Service<ConceptAnswers>();
        var scope = MapWorld.HumanVia(ContextClient.Http);   // why: the fill keeps the app's rows, the owner over HTTP

        for (var i = 0; i < 2; i++)
        {
            var concepts = await answers.Concepts(scope, new ConceptsQuery(MapRead.Current, new ConceptPage()), TestContext.Current.CancellationToken);
            var glossary = await answers.Glossary(scope, new ConceptGlossaryQuery(MapRead.Current, Repo: null), TestContext.Current.CancellationToken);
            Assert.True(concepts.IsSuccess);
            Assert.True(glossary.IsSuccess);
        }

        Assert.Equal(loadedByPublish, _counting.Loads);
    }

    /// <summary>Counts the calls that load a map's graph, then asks the fake store.</summary>
    private sealed class CountingGraphStore : IGraphStore
    {
        public FakeGraphStore Inner { get; set; } = null!;

        public int Loads { get; private set; }

        public ValueTask<Result<GraphSnapshot>> Read(int version, CancellationToken cancellationToken)
        {
            Loads++;
            return Inner.Read(version, cancellationToken);
        }

        public ValueTask<Result<MapSnapshot?>> Snapshot(bool draft, CancellationToken cancellationToken)
        {
            Loads++;
            return Inner.Snapshot(draft, cancellationToken);
        }

        public ValueTask<Result<MapSnapshot?>> SnapshotAt(int version, CancellationToken cancellationToken)
        {
            Loads++;
            return Inner.SnapshotAt(version, cancellationToken);
        }

        public ValueTask<Result<MapVersion?>> Current(CancellationToken cancellationToken) => Inner.Current(cancellationToken);

        public ValueTask<Result<IReadOnlyList<MapVersion>>> Versions(CancellationToken cancellationToken) => Inner.Versions(cancellationToken);

        public ValueTask<Result<IReadOnlyList<MapOverride>>> Overrides(CancellationToken cancellationToken) => Inner.Overrides(cancellationToken);

        public ValueTask<Result<MapVersion>> SaveCurrent(MapImport map, DateTimeOffset created, CancellationToken cancellationToken) => Inner.SaveCurrent(map, created, cancellationToken);

        public ValueTask<Result<int>> Delete(IReadOnlyList<int> versions, CancellationToken cancellationToken) => Inner.Delete(versions, cancellationToken);

        public ValueTask<Result<MapVersion>> SaveDraft(MapImport map, DateTimeOffset created, CancellationToken cancellationToken) => Inner.SaveDraft(map, created, cancellationToken);

        public ValueTask<Result<MapVersion>> ReplaceDraft(int draft, MapImport map, DateTimeOffset created, CancellationToken cancellationToken) => Inner.ReplaceDraft(draft, map, created, cancellationToken);

        public ValueTask<Result<MapVersion>> OpenDraft(DateTimeOffset created, CancellationToken cancellationToken) => Inner.OpenDraft(created, cancellationToken);

        public ValueTask<Result<MapVersion>> Promote(int draft, CancellationToken cancellationToken) => Inner.Promote(draft, cancellationToken);

        public ValueTask<Result<int>> AppendOverrides(IReadOnlyList<MapOverride> overrides, CancellationToken cancellationToken, int? expectedDraft = null) => Inner.AppendOverrides(overrides, cancellationToken, expectedDraft);

        public ValueTask<Result<IReadOnlyList<MapHead>>> Heads(int version, CancellationToken cancellationToken) => Inner.Heads(version, cancellationToken);

        public ValueTask<Result<MapPublishState>> Held(CancellationToken cancellationToken) => Inner.Held(cancellationToken);

        public ValueTask<Result<MapHold>> Hold(MapHold hold, CancellationToken cancellationToken) => Inner.Hold(hold, cancellationToken);

        public ValueTask<Result<Unit>> Release(int version, CancellationToken cancellationToken) => Inner.Release(version, cancellationToken);
    }
}
