using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>The links a workflow step's agent leaves on its run's card.</summary>
/// <param name="cards">The card writer, which refuses a hands-off card.</param>
/// <param name="repoOf">A checkout's 'owner/name', or null when it has no usable origin.</param>
internal sealed class CardAgentLinks(IBoardWritePort cards, Func<string, CancellationToken, ValueTask<string?>> repoOf) : ICardAgentLinks
{
    /// <summary>The start of what a run's own link says it is from: a person's link says something else, or nothing.</summary>
    internal const string FromRun = "run ";

    public ValueTask Link(WorkflowRun run, LaunchId launch, AgentId agent, string checkout, string branch, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
