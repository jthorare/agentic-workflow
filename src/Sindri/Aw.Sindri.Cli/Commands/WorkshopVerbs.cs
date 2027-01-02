using System.Buffers;
using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Workflows.Http;
using Aw.Sindri.Core;
using WorkshopApproval = Aw.Sindri.Contracts.Home.Http.WorkshopApproval;

namespace Aw.Sindri.Cli.Commands;

/// <summary>
/// 'sindri workshop show|approve|draft|start|status|stop' (issues 7047 and 6114): how the app of a checkout starts, a person's yes to it, and the app itself (<see cref="WorkshopRunVerbs"/>). Without --worktree and --repo it is the checkout of the current directory. 'approve' takes the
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
    // the server answers the same code when the files changed after the person read them
    private static readonly ErrorDefinition _changed = new("SND-WORKSHOP-003", ErrorKind.Conflict, "The workshop file changed");

    internal const string Usage = "usage: sindri workshop show [--repo <r>] [--worktree <path>] [--json] | approve <hash> [--repo <r>] [--worktree <path>] [--json] | draft [<hash>] [--repo <r>] [--worktree <path>] [--json] | start [--repo <r>] [--worktree <path>] [--no-wait] [--json] | status [<run>] [--json] | stop <run> [--json]";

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
            return await output.Error(SindriErrors.AuthRefused.With($"a person {(string.Equals(line.Verb, "approve", StringComparison.Ordinal) ? "approves" : "writes the draft")} at the keyboard (fix: run sindri workshop {line.Verb} {typed} in a terminal)")).ConfigureAwait(false);
        }

        var down = ensureRunning is null ? null : await ensureRunning(line.Verb is not ("status" or "stop"), ct).ConfigureAwait(false);
        return down is not null
            ? await output.Error(down).ConfigureAwait(false)
            : await Dispatch(line, ct).ConfigureAwait(false);
    }

    private Task<int> Dispatch(WorkshopVerbLine line, CancellationToken ct)
    {
        var worktree = line.Worktree is { } named ? Path.GetFullPath(named, directory) : line.Repo is null ? directory : null;
        return line.IsRun ? new WorkshopRunVerbs(client, output, clock).Run(line, worktree, ct)
            : string.Equals(line.Verb, "draft", StringComparison.Ordinal) ? Draft(line, worktree, ct)
            : ShowOrApprove(line, worktree, ct);
    }

    private async Task<int> ShowOrApprove(WorkshopVerbLine line, string? worktree, CancellationToken ct)
    {
        var read = await client.Get<GetWorkshopResponse>(SindriRoutes.WorkshopRoot + Query(line.Repo, worktree), ct).ConfigureAwait(false);
        return line.Operand is { } hash && !read.IsError ? await Approve(read.Value.Value, hash, line.Json, ct).ConfigureAwait(false) : await Show(read, line.Json, Text).ConfigureAwait(false);
    }

    private async Task<int> Approve(GetWorkshopResponse workshop, string hash, bool json, CancellationToken ct)
    {
        if (!string.Equals(workshop.Hash, hash, StringComparison.Ordinal))
        {
            return await output.Error(
                _changed.With("this isn't the hash of the steps and settings files as they are now (fix: sindri workshop show)"))
                .ConfigureAwait(false);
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

    private async Task<int> Draft(WorkshopVerbLine line, string? worktree, CancellationToken ct)
    {
        var read = await client.Get<DraftWorkshopResponse>("/sindri/workshop/draft" + Query(line.Repo, worktree), ct).ConfigureAwait(false);
        if (line.Operand is not { } hash || read.IsError)
        {
            return await Show(read, line.Json, static d => Drafted(d) + (d.Exists
                ? "this checkout has a workshop file already, so the draft can't be written\n"
                : $"nothing is written. A person writes exactly this file with: sindri workshop draft {d.Hash}\n")).ConfigureAwait(false);
        }

        var draft = read.Value.Value;
        if (!string.Equals(draft.Hash, hash, StringComparison.Ordinal))
        {
            return await output.Error(
                _changed.With("this isn't the hash of the draft (fix: sindri workshop draft)"))
                .ConfigureAwait(false);
        }

        await prompt.Question.WriteAsync((Drafted(draft) + "Write exactly this file? Type yes: ").AsMemory(), ct).ConfigureAwait(false);
        await prompt.Question.FlushAsync(ct).ConfigureAwait(false);
        var answer = await prompt.Input.ReadLineAsync(ct).ConfigureAwait(false);
        if (!string.Equals(answer?.Trim(), "yes", StringComparison.Ordinal))
        {
            return await output.Error(SindriErrors.InvalidInput.With("you didn't type yes, so nothing was written")).ConfigureAwait(false);
        }

        var written = await client.Post<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse>("/sindri/workshop/draft/write", new WriteWorkshopDraftRequest(hash, draft.Repo, draft.Worktree), ct).ConfigureAwait(false);
        return await Show(written, line.Json, static w => $"wrote {Quoted(w.Path)}\nnot approved yet: sindri workshop show\n").ConfigureAwait(false);
    }

    // why: a path comes from the repo, so it is quoted like a word of a step; a note holds only names that passed a rule
    private static string Drafted(DraftWorkshopResponse draft) => Steps(draft.Repo, draft.Worktree, draft.Steps)
        + string.Concat(draft.From.Select(static f => $"  from   {Quoted(f)}\n"))
        + string.Concat(draft.Routes.Select(static r => $"  route  {Quoted(r.Path)}  {r.State}\n"))
        + string.Concat(draft.Notes.Select(static n => $"  check  {n}\n"));

    private static string Query(string? repo, string? worktree)
    {
        string?[] parts = [repo is null ? null : "repo=" + Uri.EscapeDataString(repo), worktree is null ? null : "worktree=" + Uri.EscapeDataString(worktree)];
        return "?" + string.Join('&', parts.OfType<string>());
    }

    private static string Text(GetWorkshopResponse workshop) => Steps(workshop) + (workshop.Approval is { } yes
        ? string.Create(CultureInfo.InvariantCulture, $"approved by {yes.By} at {yes.At.UtcDateTime:yyyy-MM-dd HH:mm} UTC\n")
        : $"not approved. A person approves exactly these steps and settings files with: sindri workshop approve {workshop.Hash}\n");

    private static string Steps(GetWorkshopResponse workshop) => Steps(workshop.Repo, workshop.Worktree, workshop.Steps, workshop.SettingsFiles,
        workshop.Doubt is { } doubt ? $"  look closer: {doubt}.\n  a yes counts for commit {workshop.Commit} in this worktree only\n" : null);

    private static string Steps(string repo, string worktree, IReadOnlyList<WorkshopStep> steps, IReadOnlyList<WorkshopSettingsView>? settings = null, string? notice = null)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{repo}  {Quoted(worktree)}\n").Append(notice);
        foreach (var (at, step) in steps.Index())
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  {at + 1}. {step.Name}  {KindText(step.Kind)}\n")
                .Append(Field("run", string.Join(' ', step.Run.Select(Word))))
                .Append(Field("dir", Quoted(step.Dir))).Append(Field("settings", Quoted(step.Settings))).Append(Field("sets", settings is null ? null : Sets(settings, step))).Append(EnvLines(step.Env)).Append(Field("ready", Quoted(step.Ready)))
                .Append(step.Open ? "       opens\n" : string.Empty);
        }

        return text.ToString();
    }

    private static string EnvLines(IReadOnlyDictionary<string, string>? env) =>
        env is not { Count: > 0 }
            ? string.Empty
            : string.Concat(env.OrderBy(static p => p.Key, StringComparer.Ordinal).Select(static p => Field("env", p.Key + "=" + Quoted(EscapeLine(p.Value)))));

    private static string EscapeLine(string text) => text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    private static string KindText(WorkshopStepKind kind) => kind switch
    {
        WorkshopStepKind.Command => "command",
        WorkshopStepKind.Server => "server",
        WorkshopStepKind.App => "app",
        _ => "command",
    };

    private static string? Sets(IReadOnlyList<WorkshopSettingsView> settings, WorkshopStep step) => settings.FirstOrDefault(f => string.Equals(f.Path, step.Settings, StringComparison.Ordinal)) switch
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
