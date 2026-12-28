using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.GetWorkshop;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri workshop show|approve' (issue 7047): how the app of a checkout starts, and a person's yes to it. Without --worktree and --repo it is the checkout of the current directory. 'approve' takes the
/// hash that 'show' printed, so nobody approves steps they didn't see.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="directory">The current directory.</param>
/// <param name="ensureRunning">Starts the control plane or names why not; null: never start it.</param>
internal sealed class WorkshopVerbs(ControlPlaneClient client, Output output, string directory, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "usage: sindri workshop show [--repo <r>] [--worktree <path>] [--json] | approve <hash> [--repo <r>] [--worktree <path>] [--json]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (WorkshopVerbLine.Parse([.. args.Skip(1)]) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(true, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var worktree = line.Worktree is { } named ? Path.GetFullPath(named, directory) : line.Repo is null ? directory : null;
        return line.Operand is { } hash
            ? await Show(await client.Post<ApproveWorkshopRequest, WorkshopApproval>("/sindri/workshop/approve", new ApproveWorkshopRequest(hash, line.Repo, worktree), ct).ConfigureAwait(false), line.Json, static a => $"approved for {a.Repo}\n").ConfigureAwait(false)
            : await Show(await client.Get<GetWorkshopResponse>("/sindri/workshop" + Query(line.Repo, worktree), ct).ConfigureAwait(false), line.Json, Text).ConfigureAwait(false);
    }

    private static string Query(string? repo, string? worktree)
    {
        string?[] parts = [repo is null ? null : "repo=" + Uri.EscapeDataString(repo), worktree is null ? null : "worktree=" + Uri.EscapeDataString(worktree)];
        return "?" + string.Join('&', parts.OfType<string>());
    }

    private static string Text(GetWorkshopResponse workshop)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{workshop.Repo}  {workshop.Worktree}\n");
        foreach (var (at, step) in workshop.Steps.Index())
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  {at + 1}. {step.Name}  {(step.Kind == WorkshopStepKind.Server ? "server" : "command")}  {string.Join(' ', step.Run.Select(Word))}{Extras(step)}\n");
        }

        _ = workshop.Approval is { } yes
            ? text.Append(CultureInfo.InvariantCulture, $"approved by {yes.By} at {yes.At.UtcDateTime:yyyy-MM-dd HH:mm} UTC\n")
            : text.Append(CultureInfo.InvariantCulture, $"not approved. A person approves exactly these steps with: sindri workshop approve {workshop.Hash}\n");
        return text.ToString();
    }

    private static string Extras(WorkshopStep step) => string.Concat(
        step.Dir is null ? string.Empty : "  in " + step.Dir,
        step.Settings is null ? string.Empty : "  settings " + step.Settings,
        step.Ready is null ? string.Empty : "  ready at " + step.Ready,
        step.Open ? "  opens" : string.Empty);

    // why: a word with a space or a quote in it is shown quoted, so "a b" never reads as two words
    private static string Word(string word) => word.Length > 0 && !word.AsSpan().ContainsAny(" '\"\\") ? word : "'" + word.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    private async Task<int> Show<T>(Result<ApiAnswer<T>> answer, bool json, Func<T, string> render)
    {
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(render(answer.Value.Value), 0).ConfigureAwait(false);
    }
}
