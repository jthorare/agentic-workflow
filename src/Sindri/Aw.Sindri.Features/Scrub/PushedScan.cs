using Aw.Kernel;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Features.Scrub;

/// <summary>The scan of 'scrub --pushed' (issue 5377). Red: it answers that nothing was found without looking.</summary>
/// <param name="commits">The commits the remote does not have.</param>
/// <param name="diff">The lines a commit added.</param>
/// <param name="finder">Names the rule and value of each secret on a line.</param>
/// <param name="scrubber">Takes a secret out of a file name.</param>
internal sealed class PushedScan(IOutgoingCommits commits, IDiffContent diff, ISecretFinder finder, ITextScrubber scrubber)
{
    internal ValueTask<Result<ScrubResponse>> Run(string? repo, IReadOnlyList<string> pushed, CancellationToken cancellationToken)
    {
        _ = (commits, diff, finder, scrubber, repo, pushed, cancellationToken);
        return ValueTask.FromResult(Results.Success(new ScrubResponse("No secrets in the pushed commits.\n")));
    }
}
