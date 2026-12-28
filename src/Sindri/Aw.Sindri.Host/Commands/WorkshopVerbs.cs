using System.Buffers;
using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.GetWorkshop;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri workshop show|approve|start|status|stop' (issue 7047): how the app of a checkout starts, a person's yes to it, and the app itself (<see cref="WorkshopRunVerbs"/>). Without --worktree and --repo it is the checkout of the current directory. 'approve' takes the
/// hash that 'show' printed, prints the steps again and asks: a person types yes at the keyboard. The hash alone approves nothing.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="directory">The current directory.</param>
/// <param name="prompt">Where 'approve' asks.</param>
/// <param name="clock">The time between two looks of 'start'.</param>
/// <param name="ensureRunning">Starts the control plane or names why not; null: never start it.</param>
internal sealed class WorkshopVerbs(ControlPlaneClient client, Output output, string directory, KeyboardPrompt prompt, TimeProvider clock, Func<bool, CancellationToken, Task<Error?>>? ensureRunning = null)
{
    internal const string Usage = "usage: sindri workshop show [--repo <r>] [--worktree <path>] [--json] | approve <hash> [--repo <r>] [--worktree <path>] [--json] | start [--repo <r>] [--worktree <path>] [--no-wait] [--json] | status [<run>] [--json] | stop <run> [--json]";

    private static readonly SearchValues<char> _plain = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789{}:./-_=@,+%");

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (WorkshopVerbLine.Parse([.. args.Skip(1)]) is not { } line)
        {
            return await output.Error(SindriErrors.InvalidInput.With(Usage)).ConfigureAwait(false);
        }

        if (!line.IsRun && line.Operand is { } typed && !prompt.Terminal)
        {
            return await output.Error(SindriErrors.AuthRefused.With($"a person approves at the keyboard (fix: run sindri workshop approve {typed} in a terminal)")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(true, ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var worktree = line.Worktree is { } named ? Path.GetFullPath(named, directory) : line.Repo is null ? directory : null;
        if (line.IsRun)
        {
            return await new WorkshopRunVerbs(client, output, clock).Run(line, worktree, ct).ConfigureAwait(false);
        }

        return await ReadSteps(line, worktree, ct).ConfigureAwait(false);
    }

    private async Task<int> ReadSteps(WorkshopVerbLine line, string? worktree, CancellationToken ct)
    {
        var read = await client.Get<GetWorkshopResponse>("/sindri/workshop" + Query(line.Repo, worktree), ct).ConfigureAwait(false);
        return line.Operand is { } hash && !read.IsError ? await Approve(read.Value.Value, hash, line.Json, ct).ConfigureAwait(false) : await Show(read, line.Json, Text).ConfigureAwait(false);
    }

    private async Task<int> Approve(GetWorkshopResponse workshop, string hash, bool json, CancellationToken ct)
    {
        if (!string.Equals(workshop.Hash, hash, StringComparison.Ordinal))
        {
            return await output.Error(SindriErrors.WorkshopChanged.With("this isn't the hash of the steps and settings files as they are now (fix: sindri workshop show)")).ConfigureAwait(false);
        }

        await prompt.Question.WriteAsync((Steps(workshop) + "Your yes covers these steps and settings files as they are now, not the scripts they start.\nApprove them? Type yes: ").AsMemory(), ct).ConfigureAwait(false);
        await prompt.Question.FlushAsync(ct).ConfigureAwait(false);
        var answer = await prompt.Input.ReadLineAsync(ct).ConfigureAwait(false);
        if (!string.Equals(answer?.Trim(), "yes", StringComparison.Ordinal))
        {
            return await output.Error(SindriErrors.InvalidInput.With("you didn't type yes, so nothing was approved")).ConfigureAwait(false);
        }

        // why: the checkout that was shown, so the yes can't land on another one
        var approved = await client.Post<ApproveWorkshopRequest, WorkshopApproval>("/sindri/workshop/approve", new ApproveWorkshopRequest(hash, workshop.Repo, workshop.Worktree, workshop.Doubt is null ? null : workshop.Commit), ct).ConfigureAwait(false);
        return await Show(approved, json, static a => $"approved for {a.Repo}\n").ConfigureAwait(false);
    }

    private static string Query(string? repo, string? worktree)
    {
        string?[] parts = [repo is null ? null : "repo=" + Uri.EscapeDataString(repo), worktree is null ? null : "worktree=" + Uri.EscapeDataString(worktree)];
        return "?" + string.Join('&', parts.OfType<string>());
    }

    private static string Text(GetWorkshopResponse workshop) => Steps(workshop) + (workshop.Approval is { } yes
        ? string.Create(CultureInfo.InvariantCulture, $"approved by {yes.By} at {yes.At.UtcDateTime:yyyy-MM-dd HH:mm} UTC\n")
        : $"not approved. A person approves exactly these steps and settings files with: sindri workshop approve {workshop.Hash}\n");

    private static string Steps(GetWorkshopResponse workshop)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{workshop.Repo}  {Quoted(workshop.Worktree)}\n");
        if (workshop.Doubt is { } doubt)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  look closer: {doubt}.\n  a yes counts for commit {workshop.Commit} in this worktree only\n");
        }

        foreach (var (at, step) in workshop.Steps.Index())
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  {at + 1}. {step.Name}  {(step.Kind == WorkshopStepKind.Server ? "server" : "command")}\n")
                .Append(Field("run", string.Join(' ', step.Run.Select(Word))))
                .Append(Field("dir", Quoted(step.Dir))).Append(Field("settings", Quoted(step.Settings))).Append(Field("sets", Sets(workshop, step))).Append(Field("ready", Quoted(step.Ready)))
                .Append(step.Open ? "       opens\n" : string.Empty);
        }

        return text.ToString();
    }

    private static string? Sets(GetWorkshopResponse workshop, WorkshopStep step) => workshop.SettingsFiles.FirstOrDefault(f => string.Equals(f.Path, step.Settings, StringComparison.Ordinal)) switch
    {
        null => null,
        { Found: false } => "nothing yet, the file isn't there",
        { Names.Count: 0 } => "nothing",
        var file => string.Join(", ", file.Names),
    };

    // one line for each field, so no value reads like another field
    private static string Field(string name, string? value) => value is null ? string.Empty : $"       {name,-8}  {value}\n";

    private static string Word(string word) => word.Length > 0 && !word.AsSpan().ContainsAnyExcept(_plain) ? word : Quoted(word);

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(text))]
    private static string? Quoted(string? text) => text is null ? null : "'" + text.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    private async Task<int> Show<T>(Result<ApiAnswer<T>> answer, bool json, Func<T, string> render)
    {
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false) : await output.Text(render(answer.Value.Value), 0).ConfigureAwait(false);
    }
}
