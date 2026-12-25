using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Scrub;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Pushes an agent step's branch and opens the card's draft pull request (issue 6266). Everything that decides where the push goes is Sindri's own: the local branch is the one the launch made for
/// the step (<see cref="NodeRunAddress.WorkBranch"/>), read from a checkout of the profile; the remote branch is 'sindri/&lt;card id&gt;'; the repository is the checkout's origin on a host the profile
/// allows. The push carries a lease and is never forced. Sindri's own push runs no git hook, so the secret scan of a Step's pre-push hook runs here first, in process, and a scan that can't run refuses.
/// A retry looks first: the pull request is found by its head branch and the card's marker, and a branch that already holds this commit is not pushed again.
/// </summary>
/// <param name="approved">The live profile: the checkouts and each repo's 'allowPush'.</param>
/// <param name="tips">Reads the step's branch.</param>
/// <param name="forgeRepos">Names the repository of a checkout.</param>
/// <param name="pulls">Pushes, finds and opens, with the credential the forge port holds.</param>
/// <param name="scan">The secret scan of the outgoing commits.</param>
/// <param name="scrubber">Redacts the title and the body before they leave.</param>
internal sealed class DraftPullPublisher(IApprovedProfile approved, IBranchTips tips, IForgeRepos forgeRepos, IPullRequests pulls, IPushScan scan, ITextScrubber scrubber) : IDraftPullPort
{
    public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken)
    {
        // The red commit of issue 6266: the tests name the behavior, and the next commit builds it.
        _ = (approved, tips, forgeRepos, pulls, scan, scrubber);
        throw new NotSupportedException();
    }
}
