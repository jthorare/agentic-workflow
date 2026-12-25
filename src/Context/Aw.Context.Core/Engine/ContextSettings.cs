using Aw.Context.Core.Linear;
using Aw.Context.Core.Trust;

namespace Aw.Context.Core.Engine;

/// <summary>
/// The profile's 'context:' section, checked, with its defaults (spec §8.8). Later phases add their keys as init
/// properties with defaults, so a profile written for an earlier build keeps its meaning.
/// </summary>
public sealed partial record ContextSettings
{
    /// <summary>The default doc globs.</summary>
    public static IReadOnlyList<string> DefaultDocGlobs { get; } = ["docs/**/*.md", "**/PRD*.md", "**/TDD*.md"];

    /// <summary>The default 'context.docs.directoryNames': file names that count as docs in any directory.</summary>
    public static IReadOnlyList<string> DefaultDocDirectoryNames { get; } = ["AGENTS.md", "README.md", "CONTEXT.md"];

    /// <summary>The default 'context.code.schemaGlobs': the migration and schema files the code lens's data files may name.</summary>
    public static IReadOnlyList<string> DefaultSchemaGlobs { get; } =
        ["**/migrations/**", "**/migrate/**", "**/schema/**", "**/schemas/**", "**/schema.ts", "**/*.sql", "**/*.prisma", "**/*.graphql", "**/*.gql", "**/*.proto", "**/*.avsc", "**/*.xsd", "**/*.schema.json"];

    /// <summary>The profile repos the engine maps, or null for all of them.</summary>
    public IReadOnlyList<ContextRepoName>? Repos { get; init; }

    /// <summary>The repo-relative globs whose files the repo-docs source indexes.</summary>
    public IReadOnlyList<string> DocGlobs { get; init; } = DefaultDocGlobs;

    /// <summary>'context.docs.directoryNames': file names that count as docs in any directory, on top of <see cref="DocGlobs"/>.</summary>
    public IReadOnlyList<string> DocDirectoryNames { get; init; } = DefaultDocDirectoryNames;

    /// <summary>What the doc index and the repo-docs feed index: <see cref="DocGlobs"/> plus a '**/name' glob for each of <see cref="DocDirectoryNames"/>.</summary>
    public IReadOnlyList<string> IndexedDocGlobs => [.. DocGlobs, .. DocDirectoryNames.Select(static n => "**/" + n)];

    /// <summary>The per-query deadline.</summary>
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The code lens's lexical search deadline: one git grep per implementing file and data thing, run in turn, so it gets longer than a query.</summary>
    public TimeSpan CodeDeadline { get; init; } = TimeSpan.FromSeconds(180);

    /// <summary>The git-history read's own deadline ('context.history.deadline', #1221); null (the default) means none: only the caller's cancellation bounds it, and a repo with a long history is read to the end.</summary>
    public TimeSpan? HistoryDeadline { get; init; }

    /// <summary>Below this many fused items a query reformulates once (Phase 8).</summary>
    public int MinHits { get; init; } = 3;

    /// <summary>The cascade's depth cap ('context.cascadeDepth', spec §6.1): 0 to 4, default 2; a query's depth overrides it.</summary>
    public int CascadeDepth { get; init; } = 2;

    /// <summary>The component hop's fan-out cap ('context.cascadeComponentFanOut'): 1 to 500, default 50; a code unit implementing more features is skipped and reported.</summary>
    public int CascadeComponentFanOut { get; init; } = CascadeOptions.DefaultFanOut;

    /// <summary>Whether session callers may read context at all, on any transport (spec §3). Off until approved.</summary>
    public bool SessionsEnabled { get; init; } = true;

    /// <summary>The checked 'context.sources.linear' entry for the native Linear adapter (S-6), or null when the profile names no Linear token.</summary>
    public LinearSettings? Linear { get; init; }

    /// <summary>The settings the Linear feeds are built from: <see cref="Linear"/> when a repo is in scope, else null. The one rule for whether a Linear feed exists.</summary>
    /// <param name="repos">How many repos are in scope.</param>
    /// <returns>The settings, or null for no Linear feed.</returns>
    public LinearSettings? LinearFeeds(int repos) => repos > 0 ? Linear : null;

    /// <summary>'context.index' (owned index spec §5.5, §5.6, §6, §8): the window, the chunk ceiling, retention, the dense floors and the Onyx leftover acknowledgement.</summary>
    public ContextIndexSettings Index { get; init; } = new();

    /// <summary>The checked 'context.sources.github' entry, or null when the profile names none.</summary>
    public GitHubSource? GitHub { get; init; }

    /// <summary>The checked 'context.sources.slack' entry, or null when the profile names none.</summary>
    public SlackSource? Slack { get; init; }

    /// <summary>The Linear team keys ('context.sources.linear.teams') an issue identifier alias may name; empty for none.</summary>
    public IReadOnlyList<string> LinearTeams { get; init; } = [];

    /// <summary>
    /// The profile's extra scrub patterns ('context.scrub.extraPatterns', D14), as written: <see cref="IScrubberFactory"/>
    /// checks them and every call scrubs with them, on ingest and on egress.
    /// </summary>
    public IReadOnlyList<ScrubPattern> ExtraPatterns { get; init; } = [];

    /// <summary>'context.labeling': the optional labeling pass of a map build (S-4). Off by default.</summary>
    public LabelingSettings Labeling { get; init; } = new();

    /// <summary>'context.eval.adjudicator' (S-7A): whether a backtest asks the model to label surfaces no PR touched, within 1.5M tokens per run. Off by default.</summary>
    public bool Adjudicator { get; init; }

    /// <summary>'context.code.schemaGlobs' (S-CL): repo-relative globs of the migration and schema files the code lens's data files may name; empty turns the schema scan off.</summary>
    public IReadOnlyList<string> SchemaGlobs { get; init; } = DefaultSchemaGlobs;

    /// <summary>'context.code.testGlobs' (S-CL): repo-relative globs that mark a file as a test for the code lens's lexical tests. There is no built-in list: with none written, no file is a test.</summary>
    public IReadOnlyList<string> TestGlobs { get; init; } = [];

    /// <summary>'context.extract.recognizers' (S-SK): the profile's extra surface recognizers, added to the built-in forms. Empty by default.</summary>
    public IReadOnlyList<ProfileRecognizer> Recognizers { get; init; } = [];

    /// <summary>'context.extract.graphify' (S-4): the cluster pass's time, snapshot, file and graph limits; generous defaults, 0 for no limit.</summary>
    public ClusterLimits Graphify { get; init; } = ClusterLimits.Default;

    /// <summary>'context.publish': when a refreshed map becomes the current one (retrieval spec §8.7a).</summary>
    public PublishSettings Publish { get; init; } = new();

    /// <summary>'context.conceptScan': the concept scan's tier thresholds and the model each agent CLI runs for each tier.</summary>
    public ConceptScanSettings ConceptScan { get; init; } = new();

    /// <summary>'context.models': which harnesses and models each kind of model call uses (model routing spec §3).</summary>
    public ModelsSettings Models { get; init; } = new();

    /// <summary>'context.conceptSynthesis': the pass that groups the whole record store by meaning and names each group (#1597).</summary>
    public ConceptSynthesisSettings ConceptSynthesis { get; init; } = new();

    /// <summary>'context.ranker': the feature stage and the rerank arm of the query (Phase 8). Both off by default.</summary>
    public RankerSettings Ranker { get; init; } = new();

    /// <summary>Whether a build whose structure checks would refuse the map stops ('refuse', the default) or saves a degraded note ('warn'); 'context.checks'.</summary>
    public ChecksMode Checks { get; init; } = ChecksMode.Refuse;

    /// <summary>The limits of the structure checks ('context.checks.isolated' and '.overCap'): the shares that make a map degraded or refused.</summary>
    public MapCheckLimits CheckLimits { get; init; } = new();
}
