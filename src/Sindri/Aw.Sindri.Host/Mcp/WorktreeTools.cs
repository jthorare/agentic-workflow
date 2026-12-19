using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Features.RemoveWorktree;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Host.Mcp;

/// <summary>
/// The worktree_* tools of the worktree manager (D13): worktree_create (with an optional base), worktree_list and worktree_release. Each is one call to the service its HTTP route calls, scoped to the session's repo (X-Sindri-Repo). A session
/// holds at most 3 worktrees and releases only its own, by the tracked worktreeId: a path is refused. A scoping Step's session (the call carries an instance address) is refused with SND-AUTH-002.
/// </summary>
internal static class WorktreeTools
{
    /// <summary>worktree_create's name.</summary>
    internal const string Create = "worktree_create";

    /// <summary>worktree_list's name.</summary>
    internal const string List = "worktree_list";

    /// <summary>worktree_release's name.</summary>
    internal const string Release = "worktree_release";

    private static Tool CreateTool { get; } = new()
    {
        Name = Create,
        Description = "Make a tracked git worktree of this repo for a branch, in the repo's one worktree root (never anywhere else). The branch is made at the main branch when it is new, or at base when given. A branch that exists is checked out as it is when base is its own tip (a PR branch: base 'origin/<branch>' or the branch itself). Nothing is fetched. A session holds at most 3. With reuseClean, an idle worktree of yours (clean, branch merged) is re-pointed to the branch and keeps its path and worktreeId, in place of making a new one; with none, a new one is made as usual. Answers the worktreeId and path.",
        InputSchema = ContextTools.Schema(
            new JsonObject
            {
                ["branch"] = ContextTools.Property("string", "The branch to check out, a valid git branch name that does not start with '-'"),
                ["issue"] = ContextTools.Property("string", "An issue key that prefixes the folder name"),
                ["base"] = ContextTools.Property("string", "Where the branch starts: a commit sha, a branch, 'origin/<branch>' or a tag the repo already has; it does not start with '-'. HEAD and '@' are refused (they would be the main checkout's): pass the sha of 'git rev-parse HEAD'. Default: the repo's main branch. SND-WT-008 when the repo has no such commit"),
                ["reuseClean"] = ContextTools.Property("boolean", "Re-point one of your idle worktrees (folder there, no uncommitted files, branch merged) to this branch instead of making a new one; it keeps its path and worktreeId. Default false"),
            },
            required: ["branch"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    private static Tool ListTool { get; } = new()
    {
        Name = List,
        Description = "List this repo's tracked worktrees (worktreeId, path, branch, reclaimable) and the ones nobody tracks. Give stale to keep only the reclaimable, missing and untracked ones.",
        InputSchema = ContextTools.Schema(new JsonObject { ["stale"] = ContextTools.Property("boolean", "Only reclaimable, missing and untracked worktrees") }),
        Annotations = new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = false },
    };

    private static Tool ReleaseTool { get; } = new()
    {
        Name = Release,
        Description = "Remove a worktree this session made, by its worktreeId (never a path), without --force. SND-WT-004 when it has uncommitted, untracked or unpushed work; SND-WT-007 while a process works in it; SND-AUTH-002 for another session's.",
        InputSchema = ContextTools.Schema(new JsonObject { ["worktreeId"] = ContextTools.Property("string", "The id worktree_create or worktree_list answered, 'wt_' and hex") }, required: ["worktreeId"]),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = true, IdempotentHint = true, OpenWorldHint = false },
    };

    /// <summary>The three tools.</summary>
    internal static IReadOnlyList<Tool> All { get; } = [CreateTool, ListTool, ReleaseTool];

    /// <summary>Runs the tool named <paramref name="tool"/>.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="arguments">The call's arguments.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The tool result.</returns>
    internal static async ValueTask<CallToolResult> Call(string tool, IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(services.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.Headers[SindriHeaders.Instance].ToString()))
        {
            return McpResults.Failure(services, SindriErrors.AuthRefused.With("a workflow Step's session can't manage worktrees: its folder is the one the run gave it"));
        }

        return tool switch
        {
            Create => await CallCreate(services, arguments, ct).ConfigureAwait(false),
            List => await CallList(services, arguments, ct).ConfigureAwait(false),
            _ => await CallRelease(services, arguments, ct).ConfigureAwait(false),
        };
    }

    private static async ValueTask<CallToolResult> CallCreate(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Create, arguments, "branch", "issue", "base", "reuseClean");
        var branch = McpArguments.RequiredString(Create, arguments, "branch", "feat/login");
        var issue = McpArguments.OptionalString(Create, arguments, "issue");
        var start = McpArguments.OptionalString(Create, arguments, "base");
        var reuse = McpArguments.OptionalBool(Create, arguments, "reuseClean");
        if ((refused ?? FirstError(branch.IsError ? branch.Error : null, issue.IsError ? issue.Error : null, start.IsError ? start.Error : null, reuse.IsError ? reuse.Error : null)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var answer = await services.GetRequiredService<IService<CreateWorktreeRequest, WorktreeView>>().Handle(new CreateWorktreeRequest(branch.Value, Repo: null, issue.Value, start.Value, reuse.Value ?? false), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static w => $"{w.WorktreeId?.Value} at {w.Path}");
    }

    private static Error? FirstError(params Error?[] errors) => errors.FirstOrDefault(static e => e is not null);

    private static async ValueTask<CallToolResult> CallList(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(List, arguments, "stale");
        var stale = McpArguments.OptionalBool(List, arguments, "stale");
        if ((refused ?? (stale.IsError ? stale.Error : null)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var answer = await services.GetRequiredService<IService<ListWorktreesRequest, ListWorktreesResponse>>().Handle(new ListWorktreesRequest(Repo: null, stale.Value == true), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static a => string.Create(CultureInfo.InvariantCulture, $"{a.Worktrees.Count} worktrees"));
    }

    private static async ValueTask<CallToolResult> CallRelease(IServiceProvider services, IDictionary<string, JsonElement>? arguments, CancellationToken ct)
    {
        var refused = McpArguments.Only(Release, arguments, "worktreeId");
        var id = McpArguments.RequiredString(Release, arguments, "worktreeId", "wt_0123456789ab");
        if ((refused ?? (id.IsError ? id.Error : null)) is { } error)
        {
            return McpResults.Failure(services, error);
        }

        var answer = await services.GetRequiredService<IService<RemoveWorktreeRequest, RemovedManagedWorktree>>().Handle(new RemoveWorktreeRequest(id.Value), ct).ConfigureAwait(false);
        return McpResults.From(services, answer, static r => $"removed {r.WorktreeId}");
    }
}
