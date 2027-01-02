using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Features.RemoveWorktree;
using Aw.Sindri.Features.SweepWorktrees;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri worktree create|list|remove|sweep' (D13), each with --json: clients of /sindri/worktrees. They start the control plane when it is down, so stopping 'serve' never blocks a create. A worktree is named by its
/// id ('wt_…' from 'list'), never by a path. 'create --reuse-clean' re-points an idle clean, merged tree of the caller's to the branch in place of making one. 'create --base &lt;ref&gt;' starts the branch at a commit, a branch or 'origin/&lt;branch&gt;' in place of the repo's main branch; the server checks the ref. A control plane that still runs an older build drops the base without a word, so an answer with no baseCommit to a create with --base is SND-WT-002 (exit 2) naming the tree it made. 'sweep' only lists unless --apply is given. Exit 0 ok, 1 attention (a tree with changes, SND-WT-004; the control plane is down), 2 invalid or refused.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="ensureRunning">Starts the control plane (true: this verb may launch it) or names why not; null: never start it.</param>
internal sealed class WorktreeVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "usage: sindri worktree create <branch> [--base <ref>] [--reuse-clean] [--repo <r>] [--issue <key>] [--json] | list [--repo <r>] [--stale] [--json] | remove <worktreeId> [--json] | sweep [--repo <r>] [--dry-run | --apply] [--json]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var parsed = Parse([.. args.Skip(1)]);
        if (parsed.IsError)
        {
            return await output.Error(parsed.Error).ConfigureAwait(false);
        }

        var (verb, operands, flags, values) = parsed.Value;
        var down = ensureRunning is null ? null : await ensureRunning(true, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var json = flags.Contains("--json");
        var repo = values.GetValueOrDefault("--repo");
        return verb switch
        {
            "create" => await Create(new CreateWorktreeRequest(operands[0], repo, values.GetValueOrDefault("--issue"), values.GetValueOrDefault("--base"), flags.Contains("--reuse-clean")), json, ct).ConfigureAwait(false),
            "list" => await Show(await client.Get<ListWorktreesResponse>("/sindri/worktrees" + Query(repo, flags.Contains("--stale")), ct).ConfigureAwait(false), json, Lines).ConfigureAwait(false),
            "remove" => await Show(await client.Delete<RemovedManagedWorktree>("/sindri/worktrees/" + Uri.EscapeDataString(operands[0]), ct).ConfigureAwait(false), json, static r => $"removed {r.WorktreeId} ({r.Path})\n").ConfigureAwait(false),
            _ => await Show(await client.Post<SweepWorktreesRequest, SweepWorktreesResponse>("/sindri/worktrees/sweep", new SweepWorktreesRequest(repo, flags.Contains("--apply")), ct).ConfigureAwait(false), json, Sweep).ConfigureAwait(false),
        };
    }

    private async Task<int> Create(CreateWorktreeRequest request, bool json, CancellationToken ct)
    {
        var answer = await client.Post<CreateWorktreeRequest, WorktreeView>("/sindri/worktrees", request, ct).ConfigureAwait(false);
        return request.Base is { } named && answer.IsSuccess && answer.Value.Value.BaseCommit is null
            ? await output.Error(BaseDropped(answer.Value.Value, named)).ConfigureAwait(false)
            : await Show(answer, json, static w => "created " + One(w) + "\n").ConfigureAwait(false);
    }

    private static Error BaseDropped(WorktreeView made, string named) => SindriErrors.WorktreeConflict.With(
        $"the running Sindri is an older build that ignores --base, so {made.Path} is not known to start at {named}; don't work in it (fix: 1. sindri restart; 2. sindri worktree remove {made.WorktreeId?.Value}, and git branch -d {made.Branch} when this create made the branch; then run the create again)");

    private async Task<int> Show<T>(Result<ApiAnswer<T>> answer, bool json, Func<T, string> render)
    {
        if (answer.IsError)
        {
            _ = await output.Error(answer.Error).ConfigureAwait(false);
            return string.Equals(answer.Error.Code, SindriErrors.WorktreeDirty.Code, StringComparison.Ordinal) || string.Equals(answer.Error.Code, SindriErrors.NotRunning.Code, StringComparison.Ordinal) ? 1 : 2;
        }

        return json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(render(answer.Value.Value), 0).ConfigureAwait(false);
    }

    private static string Query(string? repo, bool stale) =>
        (repo, stale) switch
        {
            (null, false) => string.Empty,
            (null, true) => "?stale=true",
            (not null, false) => "?repo=" + Uri.EscapeDataString(repo),
            (not null, true) => "?repo=" + Uri.EscapeDataString(repo) + "&stale=true",
        };

    /// <summary>One worktree as 'list' prints it.</summary>
    /// <param name="w">The worktree.</param>
    /// <returns>The line, without its end.</returns>
    internal static string One(WorktreeView w) =>
        $"{w.WorktreeId?.Value ?? "(untracked)"}  {w.Repo}  {w.Branch}  {w.Path}{(w.RemovingSince is { } since ? string.Create(CultureInfo.InvariantCulture, $"  being removed since {since.UtcDateTime:HH:mm:ss} UTC") : w.Missing ? "  missing" : w.NotRead ? "  not read in time" : w.Reclaimable ? "  reclaimable" : w.Dirty ? "  dirty" : string.Empty)}{Extras(w)}";

    // what the list knows beyond git (issue 5042), each only when it is known: the folder's size, the PR's state and the live session
    private static string Extras(WorktreeView w) =>
        (w.DiskBytes is { } bytes ? "  " + SandboxUnits.FormatSize(bytes) : string.Empty)
        + (w.PrState is { Length: > 0 } pr ? "  PR " + pr : string.Empty)
        + (w.Session is { Length: > 0 } session ? "  session " + session : string.Empty)
        + (w.Tracked ? string.Empty : w.Owner.Length > 0 ? "  " + w.Owner : "  owner unknown")
        + (w.Kept is { Length: > 0 } kept ? "  kept: " + kept : string.Empty);

    internal static string Lines(ListWorktreesResponse list)
    {
        var rows = string.Concat(list.Worktrees.Select(static w => One(w) + "\n")) + Unread(list.Worktrees.Count(static w => w.NotRead));
        if (list.UnreadRepos is { Count: > 0 } repos)
        {
            return rows + "Git timed out listing untracked worktrees in " + string.Join(", ", repos) + ".\n";
        }

        return rows.Length == 0 ? "no worktrees\n" : rows;
    }

    private static string Unread(int count) => count switch
    {
        0 => string.Empty,
        1 => "1 worktree was not read in time: git did not answer, so nobody knows if it can go\n",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} worktrees were not read in time: git did not answer, so nobody knows if they can go\n"),
    };

    private static string Sweep(SweepWorktreesResponse sweep)
    {
        var text = new StringBuilder();
        _ = text.Append(sweep.Applied ? "removed " : "would remove ")
            .Append(sweep.Reclaimed.Count.ToString(CultureInfo.InvariantCulture)).Append(" finished worktrees\n");
        foreach (var w in sweep.Reclaimed)
        {
            _ = text.Append("  ").Append(One(w)).Append('\n');
        }

        foreach (var path in sweep.Cleared ?? [])
        {
            _ = text.Append(sweep.Applied ? "  deleted the build output in " : "  would delete the build output in ").Append(path).Append('\n');
        }

        foreach (var s in sweep.Skipped)
        {
            _ = text.Append("  kept ").Append(s.WorktreeId).Append(": ").Append(s.Code).Append(' ').Append(s.Reason).Append('\n');
        }

        return text.ToString();
    }

    private sealed record Shape(int Operands, string[] Switches, string[] Values);

    private static readonly Dictionary<string, Shape> _shapes = new(StringComparer.Ordinal)
    {
        ["create"] = new(1, ["--json", "--reuse-clean"], ["--repo", "--issue", "--base"]),
        ["list"] = new(0, ["--json", "--stale"], ["--repo"]),
        ["remove"] = new(1, ["--json"], []),
        ["sweep"] = new(0, ["--json", "--dry-run", "--apply"], ["--repo"]),
    };

    private static readonly string[] _allSwitches = ["--json", "--stale", "--dry-run", "--apply", "--reuse-clean"];
    private static readonly string[] _allValues = ["--repo", "--issue", "--base"];

    private static Result<(string Verb, string[] Operands, HashSet<string> Flags, Dictionary<string, string> Values)> Parse(string[] args)
    {
        var flags = new HashSet<string>(StringComparer.Ordinal);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var operands = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (_allSwitches.Contains(args[i], StringComparer.Ordinal))
            {
                _ = flags.Add(args[i]);
            }
            else if (_allValues.Contains(args[i], StringComparer.Ordinal) && i + 1 < args.Length)
            {
                values[args[i]] = args[++i];
            }
            else
            {
                operands.Add(args[i]);
            }
        }

        var verb = operands.FirstOrDefault() ?? string.Empty;
        string[] rest = [.. operands.Skip(1)];
        return Fits(verb, rest, flags, values) ? (verb, rest, flags, values) : SindriErrors.InvalidInput.With(Usage);
    }

    private static bool Fits(string verb, string[] rest, HashSet<string> flags, Dictionary<string, string> values) =>
        _shapes.TryGetValue(verb, out var shape)
        && rest.Length == shape.Operands
        && !rest.Any(static o => o.StartsWith('-'))
        && flags.IsSubsetOf(shape.Switches)
        && values.Keys.All(k => shape.Values.Contains(k, StringComparer.Ordinal))
        && !(flags.Contains("--dry-run") && flags.Contains("--apply"));
}
