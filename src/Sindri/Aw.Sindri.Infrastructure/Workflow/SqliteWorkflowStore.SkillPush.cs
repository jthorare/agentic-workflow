using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Workflow;

internal sealed partial class SqliteWorkflowStore
{
    public Result<string> FolderSha(LoadedSkillBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        try
        {
            var root = Path.GetDirectoryName(block.Path) ?? throw new IOException("Missing skill folder");
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            digest.AppendData(Encoding.UTF8.GetBytes(block.ManifestHash + "\0"));
            var markdown = false;
            var manifest = false;
            foreach (var file in Files(root).Order(StringComparer.Ordinal))
            {
                using var stream = File.OpenRead(file);
                var hash = SHA256.HashData(stream);
                var name = Path.GetRelativePath(root, file);
                markdown |= name == "SKILL.md" && string.Equals(Convert.ToHexStringLower(hash), block.SkillMdSha, StringComparison.Ordinal);
                manifest |= name == "block.yaml";
                digest.AppendData(Encoding.UTF8.GetBytes(name + "\0"));
                digest.AppendData(hash);
            }

            return markdown && manifest ? Convert.ToHexStringLower(digest.GetHashAndReset()) : SindriErrors.RequestInvalid.With("Reload the changed skill before granting push access.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.RequestInvalid.With("Cannot verify the skill folder. Check file access and remove symbolic links.");
        }
    }

    private static IEnumerable<string> Files(string root)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(root))
        {
            var attributes = File.GetAttributes(path);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new IOException("Linked skill content");
            }

            if (!attributes.HasFlag(FileAttributes.Directory))
            {
                yield return path;
            }
            else
            {
                foreach (var nested in Files(path))
                {
                    yield return nested;
                }
            }
        }
    }

    public ValueTask<Result<int>> Grant(WorkflowRevision revision, string node, string repo, string folderSha, CancellationToken cancellationToken)
    {
        const string sql = "INSERT OR REPLACE INTO skill_push(workflow_id, revision, node, repo, spec_hash, folder_sha) " +
            "SELECT w.id, r.revision, $node, $repo, r.spec_hash, $sha FROM workflow w " +
            "JOIN workflow_revision r ON r.workflow_id=w.id AND r.revision=w.active_revision " +
            "WHERE w.id=$id AND r.revision=$revision AND r.spec_hash=$hash AND w.archived_at IS NULL";
        return RecipeSessions.Write(database, (session, token) => RecipeSessions.Execute(session,
            new SqlStatement(sql, c => c.Bind("$id", revision.WorkflowId.Value).Bind("$revision", revision.Revision).Bind("$node", node)
                .Bind("$repo", repo).Bind("$hash", revision.SpecHash).Bind("$sha", folderSha)), token), cancellationToken);
    }

    public ValueTask<Result<int>> Revoke(WorkflowId workflow, string node, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, (session, token) => RecipeSessions.Execute(session,
            new SqlStatement("DELETE FROM skill_push WHERE workflow_id=$id AND node=$node", c => c.Bind("$id", workflow.Value).Bind("$node", node)), token), cancellationToken);

    public ValueTask<Result<bool>> Approved((WorkflowId Workflow, int Revision) run, string node, string repo, string folderSha, CancellationToken cancellationToken)
    {
        const string sql = "SELECT EXISTS (SELECT 1 FROM skill_push p " +
            "JOIN workflow w ON w.id=p.workflow_id AND w.active_revision=p.revision " +
            "JOIN workflow_revision r ON r.workflow_id=w.id AND r.revision=p.revision AND r.spec_hash=p.spec_hash " +
            "WHERE w.archived_at IS NULL AND w.id=$id AND p.revision=$revision AND p.node=$node AND p.repo=$repo AND p.folder_sha=$sha)";
        return RecipeSessions.Read(database, LedgerDatabase.SkillPushVersion, empty: false, (session, token) => RecipeSessions.Exists(session,
            new SqlStatement(sql, c => c.Bind("$id", run.Workflow.Value).Bind("$revision", run.Revision).Bind("$node", node).Bind("$repo", repo).Bind("$sha", folderSha)), token), cancellationToken);
    }
}
