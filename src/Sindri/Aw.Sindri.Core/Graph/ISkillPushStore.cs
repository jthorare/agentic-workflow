using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Core.Graph;

/// <summary>Owner permission for a pushing node on one workflow revision and skill installation.</summary>
public interface ISkillPushStore
{
    /// <summary>Hashes the live skill files, refusing a stale installation.</summary>
    public Result<string> FolderSha(LoadedSkillBlock block);

    /// <summary>Writes permission for one immutable target.</summary>
    public ValueTask<Result<int>> Grant(WorkflowRevision revision, string node, string repo, string folderSha, CancellationToken cancellationToken);

    /// <summary>Serializes an approval check through credential issuance with revocation for the same node.</summary>
    public ValueTask<IDisposable> PushTurn(WorkflowId workflow, string node, CancellationToken cancellationToken);

    /// <summary>Removes every grant for this node, even if its skill has since disappeared.</summary>
    public ValueTask<Result<int>> Revoke(WorkflowId workflow, string node, CancellationToken cancellationToken);

    /// <summary>Looks for an exact, still-active permission.</summary>
    public ValueTask<Result<bool>> Approved((WorkflowId Workflow, int Revision) run, string node, string repo, string folderSha, CancellationToken cancellationToken);
}
