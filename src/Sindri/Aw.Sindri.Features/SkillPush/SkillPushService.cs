using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Features.SkillPush;

/// <summary>Requires an explicit human confirmation of the complete target before any live launch may push.</summary>
internal sealed class SkillPushService(IWorkflowStore workflows, ISkillBlocks skills, IApprovedProfile profile, ICallerContextAccessor callers)
    : IService<SkillPushRequest, SkillPushResponse>
{
    public async ValueTask<Result<SkillPushResponse>> Handle(SkillPushRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current?.Class != CallerClass.Human)
        {
            return SindriErrors.AuthRefused.With("Only the owner may change skill push permissions.");
        }

        if (workflows is not ISkillPushStore store || !NodeId.TryFrom(request.Node, out _) || request.Action is not ("preview" or "grant" or "revoke"))
        {
            return SindriErrors.RequestInvalid.With("Use preview, grant or revoke with a valid skill node and a persistent workflow store.");
        }

        return await Find(request, store, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SkillPushResponse>> Find(SkillPushRequest request, ISkillPushStore store, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: true, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var record = listed.Value.FirstOrDefault(w => w.Slug == request.Slug);
        if (record is null)
        {
            return SindriErrors.GraphNotFound.With("Unknown workflow. Check the workflow slug.");
        }

        if (request.Action == "revoke")
        {
            var removed = await store.Revoke(record.Id, request.Node, cancellationToken).ConfigureAwait(false);
            return removed.IsError ? removed.Error : new SkillPushResponse(request.Action, request.Node, "", "", 0, "", "", "");
        }

        if (record.ArchivedAt is not null || record.ActiveRevision is not { } active)
        {
            return SindriErrors.GraphNotActive.With("Activate the workflow before previewing a push permission.");
        }

        var revision = await workflows.GetRevision(record.Id, active, cancellationToken).ConfigureAwait(false);
        return revision.IsError ? revision.Error : await Apply(request, store, revision.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SkillPushResponse>> Apply(SkillPushRequest request, ISkillPushStore store, WorkflowRevision revision, CancellationToken cancellationToken)
    {
        var node = revision.Spec.Nodes.FirstOrDefault(n => n.Id.Value == request.Node && n.Type == "run_skill");
        if (node is null)
        {
            return SindriErrors.RequestInvalid.With("Choose a run_skill node in the active revision.");
        }

        var parsed = RunSkillConfig.Parse(node.Config);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        var block = skills.Loaded.FirstOrDefault(b => b.Manifest.Name == parsed.Value.Skill && b.Manifest.Pushes);
        if (block is null)
        {
            return SindriErrors.RequestInvalid.With("The loaded skill must declare pushes.");
        }

        var context = new Target(request, store, revision, block, parsed.Value.Repo);
        return await Confirm(context, cancellationToken).ConfigureAwait(false);
    }

    private sealed record Target(SkillPushRequest Request, ISkillPushStore Store, WorkflowRevision Revision, LoadedSkillBlock Block, string Repo);

    private async ValueTask<Result<SkillPushResponse>> Confirm(Target context, CancellationToken cancellationToken)
    {
        var (_, store, _, block, repo) = context;
        var latest = await profile.Latest(cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return latest.Error;
        }

        if (latest.Value?.Profile?.Repos?.FirstOrDefault(r => r.Name == repo)?.Path is not { } path)
        {
            return SindriErrors.LaunchRepoMissing.With("The skill repo must be in the active profile.");
        }

        var sha = store.FolderSha(block);
        if (sha.IsError)
        {
            return sha.Error;
        }

        return await Persist(context, path, sha.Value, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Result<SkillPushResponse>> Persist(Target context, string path, string folderSha, CancellationToken cancellationToken)
    {
        var (request, store, revision, block, repo) = context;
        var target = repo + "\n" + path;
        var binding = string.Join('\0', revision.WorkflowId.Value, revision.Revision.ToString(CultureInfo.InvariantCulture), revision.SpecHash, request.Node, target, block.Manifest.Name, folderSha);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(binding)));
        var answer = new SkillPushResponse(request.Action, request.Node, repo, block.Manifest.Name, revision.Revision, revision.SpecHash, folderSha, digest);
        if (request.Action == "preview")
        {
            return answer;
        }

        if (request.Digest != digest)
        {
            return SindriErrors.RequestInvalid.With("Preview again and supply its exact digest to grant permission.");
        }

        var grant = await store.Grant(revision, request.Node, target, folderSha, cancellationToken).ConfigureAwait(false);
        if (grant.IsError)
        {
            return grant.Error;
        }

        return grant.Value == 1 ? answer : SindriErrors.RequestInvalid.With("The active revision changed. Preview again.");
    }
}
