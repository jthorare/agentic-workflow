using Aw.Sindri.Core.Toolkits;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// The fail-closed fence of a test run (spec 2026-11-12 §5.1): every type a block's constructor takes either has a test version
/// (<see cref="Bound"/>, the wrappers of <see cref="GraphFence"/>) or is read-only and runs for real (<see cref="ReadOnly"/>). A type on neither list fails the architecture test.
/// </summary>
public static class GraphTestBindings
{
    /// <summary>The types that have a test version: each is wrapped by <see cref="GraphFence"/>.</summary>
    public static IReadOnlySet<Type> Bound { get; } = new HashSet<Type>
    {
        typeof(INotifyPort),
        typeof(ICreateItemPort),
        typeof(IQuestionPort),
        typeof(IGraphHttpPort),
        typeof(IGraphMemoryPort),
        typeof(IGraphSeenStore),
        typeof(IGraphModelPort),
        typeof(IPullCheckoutPort),
        typeof(IGraphCallPort),
        typeof(IConnectionToolPort),
        typeof(IRunningToolkits),
        typeof(IBoardWritePort),
        typeof(IBoardSettlePort),
        typeof(IBoardWakePort),
        typeof(IBoardMergePort),
        typeof(IProofGatePort),
        typeof(IDraftPullPort),
        typeof(ITriageAnswerPort),
        typeof(ILinearStatePort),
        typeof(IMetaGatePort),
        typeof(ICommandGatePort),
    };

    /// <summary>The types that are read-only and run for real in a test: the clock, the sandboxed code runner, the result reader, the loop limits, the skill catalog, the transcript reader and the loaded skill blocks ('run_skill' only reads them; its session runs in the agent loop, which a test run never starts).</summary>
    public static IReadOnlySet<Type> ReadOnly { get; } = new HashSet<Type>
    {
        typeof(TimeProvider),
        typeof(Views.IViewReader),
        typeof(Views.IProjectorStatus),
        typeof(Ledger.ILedgerReader),
        typeof(ICodeRunPort),
        typeof(IGraphResultPort),
        typeof(IForEachLimitSource),
        typeof(ISkillCatalogPort),
        typeof(IGraphTranscriptPort),
        typeof(Skills.ISkillBlocks),
        typeof(Forge.IPullRequests),
        typeof(Remote.IOwnerDevices),
        typeof(Text.ITextScrubber),   // rewrites a string in memory: no file, no network
        typeof(CardContracts.IOpenPrIndex),   // reads stored pull request records
        typeof(CardContracts.IGitHubIssueBodyReader),   // reads one issue's text from GitHub
    };
}
