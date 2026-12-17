using Aw.Context.Core.Code;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.ConceptScan;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Docs;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Eval;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Facade;
using Aw.Context.Core.History;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Locks;
using Aw.Context.Core.Map;
using Aw.Context.Core.Models;
using Aw.Context.Core.Proposals;
using Aw.Context.Core.Records;
using Aw.Context.Core.Review;
using Aw.Context.Core.ScopeGraph;
using Aw.Context.Core.Search;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Symbols;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Context.Core.Walks;
using Aw.Context.Core.WholeMap;
using Aw.Context.Features;
using Aw.Context.Testing.Code;
using Aw.Context.Testing.Concepts;
using Aw.Context.Testing.ConceptSynthesis;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Aw.Context.Testing.Fixtures;
using Aw.Context.Testing.History;
using Aw.Context.Testing.Linking;
using Aw.Context.Testing.Locks;
using Aw.Context.Testing.Map;
using Aw.Context.Testing.Records;
using Aw.Context.Testing.Review;
using Aw.Context.Testing.ScopeGraph;
using Aw.Context.Tests.EvalProbes;
using Aw.Context.Tests.Sync;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Map;

/// <summary>
/// The map facade over the fakes, composed the way Sindri composes it (AddContextFeatures), with the fixture map placed at
/// <see cref="MapPath"/>. ValidateOnBuild is off: AddContextFeatures also registers the query slices, whose ports
/// (doc index, sources) these tests don't need; resolving IContextMap still checks what the map needs.
/// </summary>
internal sealed class MapWorld : IDisposable
{
    /// <summary>The tabs map (map-tabs.json): a conflict, a suggested file link and an orphaned override.</summary>
    public static string TabsMap => MapTabsRepo.MapJson;

    public const string MapPath = "/maps/product-map.yaml";

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    /// <summary>The commit the fake repo is at.</summary>
    public const string Head = "0a1b2c3d4e5f60718293a4b5c6d7e8f901234567";

    /// <summary>The files of the fake repo at <see cref="Head"/>: the extractor finds two commands, a keybinding, a component and a setting in them; the rest is noise or private.</summary>
    public static IReadOnlyDictionary<string, string> BuildFiles { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["src/commands/ids.ts"] = "export type CommandId = \"split-vertical\" | \"close-pane\";",
        ["src/commands/registry.ts"] = "register({ id: \"split-vertical\", title: \"Split vertically\" });",
        ["src/keys.ts"] = "export const keys: Record<string, CommandId> = { \"ctrl+shift+d\": \"split-vertical\" };",
        ["src/ui/Split.tsx"] = "export function SplitPane() {}",
        ["config/settings.json"] = "{\"paneResizeStep\": 8}",
        ["config/secrets/settings.json"] = "{\"apiToken\": \"hunter2\"}",
        [".env"] = "TOKEN=hunter2",
        ["README.md"] = "# Split panes",
    };

    public MapWorld(IRepoReader? repoReader = null, IContextSource? intent = null, ICodeSearch? codeSearch = null, IFileHistory? history = null, ICodeSymbolSource? symbols = null, WholeMapRules? wholeMapRules = null, WalkOptions? walk = null, IRecordStore? records = null, ILexicalLeg? lexical = null, IIndexSync? indexSync = null, IRecordFeedCatalog? feeds = null, Action<IServiceCollection>? configure = null)
    {
        Sources = new FixedSourceCatalog(intent is null ? [Docs] : [Docs, intent]);
        Exports = new FakeExportStore(Clock);
        Reader.Put(MapPath, Maps.Fixture(), FixtureMap.Yaml);
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton<IGraphStore>(Store)
            .AddSingleton<IProposalRuns>(Store)
            .AddSingleton<IConceptHintStore>(Hints).AddSingleton<IConceptAnswerStore>(Answers = new FakeConceptAnswerStore(Store, Intents))
            .AddSingleton<IConceptSynthesisStore>(ConceptSynthesis)
            .AddSingleton<IExportStore>(Exports)
            .AddSingleton<IMapFileReader>(Reader)
            .AddSingleton<IScrubberFactory>(new FakeScrubberFactory())
            .AddSingleton<ISourceCatalog>(Sources)
            .AddSingleton<IDocIndex>(new FakeDocIndex(Clock))
            .AddSingleton<IIdGenerator>(new SequentialIdGenerator())
            .AddSingleton<IProbeFileReader>(new NoProbes())
            .AddSingleton<IProbeReportStore>(new NoProbes())
            .AddSingleton(repoReader ?? new FakeRepoReader(Repos[0], Head, BuildFiles))
            .AddSingleton<IDefaultBranch>(DefaultBranch)
            .AddSingleton<IRepoRemote>(Remotes)
            .AddSingleton(codeSearch ?? new FakeCodeSearch(Repos[0], Head, BuildFiles))
            .AddSingleton(symbols ?? new NoCodeSymbolSource())
            .AddSingleton<IIntentStore>(Intents).AddRecordFakes().AddSingleton(records ?? Records).AddSingleton(lexical ?? new FakeLexicalLeg())
            .AddSingleton<ISourceIdentityStore>(Identities).AddSingleton<ISourceViewers>(Viewers).AddSingleton<ILinearLookups>(Lookups).AddSingleton<ILinearLookupStore>(LookupStore).AddSingleton<ILinearProjectUpdates>(ProjectUpdates).AddSingleton<ILinearProjectUpdateStore>(ProjectUpdateStore).AddSingleton<IStoreFiles>(StoreFiles).AddSingleton<IStoreUpkeep>(new FakeStoreUpkeep())
            .AddSingleton(history ?? new FakeFileHistory(Repos[0], new HistoryWorld(Head, [])))
            .AddSingleton<IModelPort>(Model)
            .AddSingleton<IClusterSource>(Clusters)
            .AddSingleton<ILabeler>(Labeler)
            .AddSingleton<IHeavyJobLock>(HeavyLock)
            .AddSingleton<IReviewFileStore>(ReviewFiles)
            .AddSingleton<ICurrentUser>(new FakeCurrentUser())
            .AddSingleton(wholeMapRules ?? WholeMapRules.Default)
            .AddSingleton<IScopeRunStore>(new FakeScopeRunStore())
            .AddSingleton<IMapSearchIndexFactory>(new Context.Infrastructure.Search.SqliteMapSearchIndexFactory())
            .AddContextFeatures();
        AddOverrides(services, (walk, indexSync, feeds), configure);

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = true });
        _scope = _provider.CreateScope();
    }

    /// <summary>The publish fill of the kept concepts answers runs inside the publish call (issue 3676), so a test never races a background fill.</summary>
    private static void AddInlineFills(IServiceCollection services)
    {
        _ = services.AddSingleton<IConceptAnswerFills>(static sp => new InlineConceptAnswerFills(async (scope, ct) =>
        {
            await using var own = sp.CreateAsyncScope();
            await own.ServiceProvider.GetRequiredService<ConceptAnswers>().Fill(scope, ct);
        }));
    }

    /// <summary>What a test replaces after AddContextFeatures: the walk options and the owned index's sync port and its record feeds.</summary>
    private static void AddOverrides(IServiceCollection services, (WalkOptions? Walk, IIndexSync? IndexSync, IRecordFeedCatalog? Feeds) overrides, Action<IServiceCollection>? configure)
    {
        AddInlineFills(services);
        var (walk, indexSync, feeds) = overrides;
        configure?.Invoke(services);
        if (feeds is not null)
        {
            _ = services.AddSingleton(feeds);
        }

        if (walk is not null)
        {
            _ = services.AddSingleton(walk);
        }

        if (indexSync is not null)
        {
            _ = services.AddSingleton(indexSync);
        }
    }

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.Parse("2026-08-01T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    public FakeGraphStore Store { get; } = new();

    /// <summary>The kept concepts and glossary answers, over <see cref="Store"/> and <see cref="Intents"/>.</summary>
    public FakeConceptAnswerStore Answers { get; }

    public FakeConceptHintStore Hints { get; } = new();

    /// <summary>The synthesized concepts the index-decisions run writes.</summary>
    public FakeConceptSynthesisStore ConceptSynthesis { get; } = new();

    public FakeDefaultBranch DefaultBranch { get; } = new();

    /// <summary>The origin remote of each repo's checkout.</summary>
    public FakeRepoRemote Remotes { get; } = new();

    /// <summary>The record store the build reads, unless the world was given another.</summary>
    public FakeRecordStore Records { get; } = new();

    /// <summary>Who the owner is in each source: what the viewer step of a Linear projects tick writes.</summary>
    public FakeSourceIdentityStore Identities { get; } = new();

    /// <summary>The Linear viewer the tick asks (answers only for settings that configure Linear).</summary>
    public FakeSourceViewers Viewers { get; } = new();

    /// <summary>The Linear pickers' lists the issue tick asks for (an empty answer unless a test sets one).</summary>
    public FakeLinearLookups Lookups { get; } = new();

    /// <summary>Where the issue tick keeps the pickers' lists.</summary>
    public FakeLinearLookupStore LookupStore { get; } = new();

    /// <summary>What Linear serves as project updates on the projects tick.</summary>
    public FakeLinearProjectUpdates ProjectUpdates { get; } = new();

    /// <summary>Where the projects tick keeps the project updates.</summary>
    public FakeLinearProjectUpdateStore ProjectUpdateStore { get; } = new();

    public FakeIntentStore Intents { get; } = new();

    public FakeModelPort Model { get; } = new();

    public FakeExportStore Exports { get; }

    /// <summary>The store files the 'context:store' check reads.</summary>
    public FakeStoreFiles StoreFiles { get; } = new();

    public FakeClusterSource Clusters { get; } = new();

    public FakeLabeler Labeler { get; } = new();

    public FakeHeavyJobLock HeavyLock { get; } = new();

    public FakeReviewFileStore ReviewFiles { get; } = new();

    public FakeMapFileReader Reader { get; } = new();

    /// <summary>How many whole-map answers were built rather than served from the cache.</summary>
    internal int WholeMapBuilds => _scope.ServiceProvider.GetRequiredService<Features.GetWholeMap.WholeMapCache>().Builds;

    /// <summary>How many search indexes were built rather than served from the cache.</summary>
    internal int SearchBuilds => _scope.ServiceProvider.GetRequiredService<Features.SearchMap.MapSearchCache>().Builds;

    /// <summary>A scoped service of the world, for internals a test drives directly.</summary>
    internal T Service<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public IContextMap Map => _scope.ServiceProvider.GetRequiredService<IContextMap>();

    /// <summary>The whole facade (S-3b: graph reads and queries over the imported map).</summary>
    public IContextEngine Engine => _scope.ServiceProvider.GetRequiredService<IContextEngine>();

    /// <summary>The sources the queries search: repo-docs over the fixture's docs by default.</summary>
    public FakeContextSource Docs { get; } = FakeContextSource.FixtureDocs();

    public FixedSourceCatalog Sources { get; }

    public static IReadOnlyList<ContextRepo> Repos { get; } = [new(ContextRepoName.From(FixtureMap.Repo), "/work/aw-split-panes"), new(ContextRepoName.From("other"), "/work/other")];

    public static ContextScope Human { get; } = new(Settings: null, Repos, new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));

    /// <summary>A human whose call arrives through <paramref name="client"/> (the app is plain HTTP; the CLI, MCP and services are the others).</summary>
    public static ContextScope HumanVia(ContextClient client) => new(Settings: null, Repos, new ContextCaller(ContextCallerKind.Human, Repo: null, client));

    /// <summary>A human's scope with the given 'context:' section (JSON) over the repos, or over <paramref name="repos"/> when given.</summary>
    public static ContextScope HumanWith(string sectionJson, IReadOnlyList<ContextRepo>? repos = null)
    {
        using var section = System.Text.Json.JsonDocument.Parse(sectionJson);
        return new(section.RootElement.Clone(), repos ?? Repos, new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Cli));
    }

    /// <summary>The section that maps only the fixture repo (the fake repo reader knows no other).</summary>
    public const string OnlyFixtureRepo = """{"repos":["aw-split-panes"]}""";

    public static ContextScope Session(string? repo, bool enabled = true)
    {
        using var section = System.Text.Json.JsonDocument.Parse(enabled ? """{"sessions":{"enabled":true}}""" : """{"sessions":{"enabled":false}}""");
        return new(section.RootElement.Clone(), Repos, new ContextCaller(ContextCallerKind.Session, repo is null ? null : ContextRepoName.From(repo), ContextClient.Http));
    }

    public static CancellationToken None => TestContext.Current.CancellationToken;

    /// <summary>YAML from lines (one string per line).</summary>
    public static string Yaml(params string[] lines) => string.Join('\n', lines) + "\n";

    /// <summary>Imports a map written as YAML (placed at '/maps/other.yaml').</summary>
    public async Task<MapImported> ImportYaml(string yaml)
    {
        const string path = "/maps/other.yaml";
        Reader.Put(path, Maps.Parse(yaml), yaml);
        var preview = await Map.PreviewMap(path, Human, None);
        Assert.True(preview.IsSuccess, preview.IsError ? preview.Error.Message : null);
        var imported = await Map.ImportMap(path, preview.Value.Hash, Human, None);
        Assert.True(imported.IsSuccess, imported.IsError ? imported.Error.Message : null);
        return imported.Value;
    }

    /// <summary>Imports the fixture map with its own hash.</summary>
    public async Task<MapImported> ImportFixture()
    {
        var preview = await Map.PreviewMap(MapPath, Human, None);
        var imported = await Map.ImportMap(MapPath, preview.Value.Hash, Human, None);
        Assert.True(imported.IsSuccess, imported.IsError ? imported.Error.Message : null);
        return imported.Value;
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
