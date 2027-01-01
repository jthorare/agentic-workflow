using System.Text.Json;
using System.Text.Json.Serialization;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Drafts a checkout's workshop file from its package.json files, launch settings and compose file, and writes a new file. It starts no process.</summary>
internal sealed class FileWorkshopDrafts : IWorkshopDrafts
{
    private static readonly string[] _likely = ["web", "app", "frontend", "client", "ui"];

    private static readonly JsonSerializerOptions _json = new(AwJson.CreateOptions(WorkshopJsonContext.Default, indented: true)) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <inheritdoc />
    public ValueTask<Result<WorkshopDraft>> Draft(string worktree, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Make(new RepoFolder(RealPath.Normal(worktree))));
    }

    /// <inheritdoc />
    public ValueTask<Result<string>> Write(string worktree, WorkshopPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Keep(RealPath.Normal(worktree), plan));
    }

    private static Result<WorkshopDraft> Make(RepoFolder repo)
    {
        var parts = new DraftParts();
        NodeDraft.Add(repo, parts);
        DotnetDraft.Add(repo, parts);
        ComposeDraft.Processes(repo, parts);
        if (parts.Servers.Count == 0)
        {
            return SindriErrors.WorkshopNothingToDraft.With("no dev or start script, web launch profile or process-compose processes");
        }

        ComposeDraft.Add(repo, parts);
        var servers = Opening(parts);
        parts.Note("Each server's \"ready\" is '/'. Name a path that shows a page where '/' shows none.");
        var plan = WorkshopPlan.Create([.. parts.Commands, .. servers]);
        return plan.IsError ? plan.Error : new WorkshopDraft(plan.Value, [.. parts.From], parts.Notes, repo.Has(WorkshopPlan.RelativePath));
    }

    // exactly one server's page opens; a person moves "open" when the guess is wrong
    private static IEnumerable<WorkshopStep> Opening(DraftParts parts)
    {
        if (parts.Servers.Count == 1)
        {
            return parts.Servers;
        }

        var open = parts.Servers.FirstOrDefault(static s => _likely.Contains(s.Name, StringComparer.Ordinal)) ?? parts.Servers.FirstOrDefault(s => parts.Pages.Contains(s.Name)) ?? parts.Servers[0];
        parts.Note($"The page of '{open.Name}' opens. Move \"open\" when another server is the app.");
        return parts.Servers.Select(s => s with { Open = ReferenceEquals(s, open) });
    }

    private static Result<string> Keep(string root, WorkshopPlan plan)
    {
        var folder = Path.Combine(root, ".agentic-workflow");
        var target = Path.Combine(root, WorkshopPlan.RelativePath);
        if (RealPath.Of(folder) is not { } real || !string.Equals(real, folder, StringComparison.Ordinal))
        {
            return SindriErrors.WorkshopFileInvalid.With(".agentic-workflow is a link, so nothing was written");
        }

        var file = new WorkshopFile(1, [.. plan.Steps.Select(static s => new WorkshopFileStep(s.Name, s.Kind, s.Run, s.Dir, s.Ready, s.Settings, s.Open))]);
        try
        {
            _ = Directory.CreateDirectory(folder);

            // why: CreateNew fails on a file and on a link that is there, so nothing is ever replaced
            using var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
            stream.Write(AwJson.Serialize(file, _json));
            stream.WriteByte((byte)'\n');
            return target;
        }
        catch (IOException) when (Path.Exists(target) || new FileInfo(target).LinkTarget is not null)
        {
            return SindriErrors.WorkshopFileExists.With(target + " is there already and was left as it is");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopFileInvalid.With("the file can't be written: " + e.Message);
        }
    }
}
