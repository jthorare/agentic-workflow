using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Asked before a card brings an ended agent back by itself: the repo's folder must be in the settings and usable, and a step's agent, which comes back with
/// its step's settings, must have a step Sindri can still read (issue 6752).
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardResumeGate(IBoardViewReader views, IApprovedProfile profiles,
    IWorkflowRunStore runs, IWorkflowStore workflows, IRepoCheckouts folders)
{
    private const string Unknown = "Sindri can't tell what settings this step's agent had, so it doesn't come back by itself. Your message waits. Take it back, or run the card's workflow again.";

    private const string NoSettings = "Sindri can't tell what settings this step's agent had, so it doesn't come back by itself. Your message waits. Press Start to give it to a new agent, or run the card's workflow again.";

    /// <summary>What holds an ended agent back: a step that never comes back, then an agent that only a press brings back, then what the person can put right.</summary>
    /// <param name="gate">The gate, or null where none is asked.</param>
    /// <param name="last">The ended launch.</param>
    /// <param name="pressed">True for a person's own press.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal static async ValueTask<Result<CardResumeHold?>> Holds(CardResumeGate? gate, LaunchRow last, bool pressed, CancellationToken cancellationToken)
    {
        if (pressed || CardAgents.ComesBackUnasked(last.Target.Value))
        {
            return gate is null ? Results.Success<CardResumeHold?>(value: null) : await gate.Blocks(last, cancellationToken).ConfigureAwait(false);
        }

        var permanent = gate is null ? Results.Success<CardResumeHold?>(value: null) : await gate.Permanent(last, cancellationToken).ConfigureAwait(false);
        return permanent.IsError || permanent.Value is not null ? permanent : CardAgents.OnlyByPress(last.Target.Value);
    }

    /// <summary>A hold that nothing can lift (such as a 'run_skill' step or a gone run), without touching folder or repo checks.</summary>
    internal async ValueTask<Result<CardResumeHold?>> Permanent(LaunchRow last, CancellationToken cancellationToken)
    {
        var origin = await Origin(last, cancellationToken).ConfigureAwait(false);
        if (origin.IsError || origin.Value.Step is not { } step)
        {
            return origin.IsError ? origin.Error : Results.Success<CardResumeHold?>(value: null);
        }

        var (hold, _) = await ReadWritten(step.Step, cancellationToken).ConfigureAwait(false);
        return Results.Success(hold);
    }

    internal async ValueTask<Result<CardResumeHold?>> Blocks(LaunchRow last, CancellationToken cancellationToken)
    {
        var settings = await Settings(last, cancellationToken).ConfigureAwait(false);
        return settings.IsError || settings.Value is not null ? settings : await NoFolder(last, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<CardResumeHold?>> NoFolder(LaunchRow last, CancellationToken cancellationToken)
    {
        var approved = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var item = await views.Get<ItemRow>(ViewNames.Items, last.Item.Value, cancellationToken).ConfigureAwait(false);
        if (approved.IsError || item.IsError)
        {
            return approved.IsError ? approved.Error : item.Error;
        }

        var repos = approved.Value?.Profile.Repos;
        var repo = item.Value?.Repo ?? last.Repo;
        if (Missing(last, repo, repos) is { } name)
        {
            return Absent(name, last);
        }

        return Results.Success(Unusable(last, repo, repos));
    }

    // why: a start in a folder that isn't there fails three times before the message is given back (#6964), so nothing is asked
    private CardResumeHold? Unusable(LaunchRow last, RepoName? repo, IReadOnlyList<RepoEntry>? repos)
    {
        var path = ResumeChain.RepoOfFolder(last.Folder, repos) ?? repos?.FirstOrDefault(r => string.Equals(r.Name, repo?.Value, StringComparison.Ordinal))?.Path;
        if (path is null)
        {
            return null;
        }

        return At(path, last) ?? (Elsewhere(last.Folder, path, repos) is { } was ? LeftBehind(was, last) : null);
    }

    // why: a conversation is found only in the folder it began in, which a changed path in the settings no longer leads to
    private static string? Elsewhere(string? ran, string path, IReadOnlyList<RepoEntry>? repos) =>
        ran is not null && ResumeChain.RepoOfFolder(ran, repos) is null && !string.Equals(ran.TrimEnd('/'), path.TrimEnd('/'), StringComparison.Ordinal) ? ran : null;

    private CardResumeHold? LeftBehind(string folder, LaunchRow last) =>
        folders.Reach(folder) == FolderReach.Present
            ? null
            : Folder($"The folder {folder} where this agent worked is missing, so put it back and {CardAgents.Then(last.Target.Value)}. Your message waits.");

    private CardResumeHold? At(string path, LaunchRow last)
    {
        var reach = folders.Reach(path);
        if (reach == FolderReach.Present)
        {
            return null;
        }

        return Folder(reach == FolderReach.Gone
            ? $"The folder {path} is missing, so put it back and {CardAgents.Then(last.Target.Value)}. Your message waits."
            : $"Sindri can't read the folder {path}, so let your user read it and {CardAgents.Then(last.Target.Value)}. Your message waits.");
    }

    private static CardResumeHold Folder(string note) => new(SindriErrors.LaunchRepoMissing.With(note), note);

    private static CardResumeHold Absent(string repo, LaunchRow last)
    {
        var note = $"The repo '{repo}' isn't in Sindri's settings, so the agent can't come back yet. Add it and {CardAgents.Then(last.Target.Value)}. Your message waits.";
        return new CardResumeHold(SindriErrors.LaunchRepoMissing.With(note), note);
    }

    // the repo's name when neither the settings nor the folder the agent ran in give a path for it
    private static string? Missing(LaunchRow last, RepoName? repo, IReadOnlyList<RepoEntry>? repos) =>
        repo is { } named && repos is not null && !repos.Any(r => string.Equals(r.Name, named.Value, StringComparison.Ordinal)) && ResumeChain.RepoOfFolder(last.Folder, repos) is null
            ? named.Value
            : null;

    private async ValueTask<Result<CardResumeHold?>> Settings(LaunchRow last, CancellationToken cancellationToken)
    {
        var origin = await Origin(last, cancellationToken).ConfigureAwait(false);
        if (origin.IsError)
        {
            return origin.Error;
        }

        var (step, known, whole) = origin.Value;
        if (step is null)
        {
            return known && whole ? Results.Success<CardResumeHold?>(value: null) : Hold(Unknown);
        }

        var (hold, settings) = await ReadWritten(step.Step, cancellationToken).ConfigureAwait(false);
        return settings is { } found
            ? await Lacking(last, await Filled(found, step.Step, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false)
            : Results.Success(hold);
    }

    // classifies a step's recorded settings: transient read error -> Unknown, gone/run_skill -> ForGood NoSettings, else the settings json
    private async ValueTask<(CardResumeHold? Hold, JsonObject? Settings)> ReadWritten(LaunchStep step, CancellationToken cancellationToken)
    {
        var written = await Written(step, cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return (Hold(Unknown), null);   // why: a read that failed may work the next time, so the conversation is not given up
        }

        return written.Value is { } settings ? (null, settings) : (Hold(NoSettings) with { ForGood = true }, null);
    }

    private async ValueTask<Result<(LaunchRow? Step, bool Known, bool Whole)>> Origin(LaunchRow last, CancellationToken cancellationToken)
    {
        // why: an open launch that isn't a step can never trace back to one, and a direct step row needs no launch-table scan
        var (direct, wholeDirect) = ResumeChain.StepRow(last, []);
        if (direct is not null && last.ResumableId is not null)
        {
            return (direct, true, true);
        }

        if (direct is null && wholeDirect && last.Mode == LaunchMode.Open)
        {
            return (null, true, true);
        }

        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        // why: the launch plan refuses a conversation it can't trace to its opening, so it is asked nothing and the card says why
        var whole = ResumeChain.StepRow(last, listed.Value).Whole;
        var (step, known) = ResumeChain.Origin(last, [.. listed.Value.Where(l => l.Item == last.Item)]);
        return (step, known, whole);
    }

    // why: a repo the step needs can be put back, so nothing is asked until then and the card says which
    private async ValueTask<Result<CardResumeHold?>> Lacking(LaunchRow last, JsonObject settings, CancellationToken cancellationToken)
    {
        var approved = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var config = RunAgentConfig.Parse(settings);
        if (config.IsError || approved.Value?.Profile.Repos is not { } repos)
        {
            return Results.Success<CardResumeHold?>(value: null);
        }

        // why: a name Sindri could not fill in is left to the launch, which reads it again and says what is wrong
        var names = config.Value.ReadOnlyRepos.Prepend(config.Value.Repo).Where(static name => !IsReference(name)).ToList();
        if (names.Find(name => !repos.Any(r => string.Equals(r.Name, name, StringComparison.Ordinal))) is { } missing)
        {
            return Absent(missing, last);
        }

        var unusable = names
            .Select(name => At(repos.First(r => string.Equals(r.Name, name, StringComparison.Ordinal)).Path, last))
            .FirstOrDefault(static hold => hold is not null);
        return Results.Success(unusable);
    }

    // why: a repo written as '{{route.result.repo}}' is no name; the step's own row holds the settings the run filled in (issue 7132)
    private async ValueTask<JsonObject> Filled(JsonObject written, LaunchStep step, CancellationToken cancellationToken)
    {
        if (RunAgentConfig.Parse(written) is not { IsSuccess: true, Value: var config } || !config.ReadOnlyRepos.Prepend(config.Repo).Any(IsReference))
        {
            return written;
        }

        var rows = await runs.NodeRuns(WorkflowRunId.From(step.Run!), cancellationToken).ConfigureAwait(false);   // why: 'Written' has read this run
        var input = rows.IsError ? null : rows.Value.FirstOrDefault(r => string.Equals(r.NodeId.Value, step.Node, StringComparison.Ordinal) && r.ItemIndex == step.LoopItem)?.Input;
        return Settings(input) ?? written;
    }

    // null for an input that was cut at 64 KB or blocked by the redactor: it holds no settings
    private static JsonObject? Settings(string? input)
    {
        try
        {
            return input is not null && JsonNode.Parse(input) is JsonObject filled && filled.ContainsKey("repo") ? filled : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsReference(string name) => name.Contains("{{", StringComparison.Ordinal);

    // what the run's own revision still says the step's run_agent node was: a resume takes its settings from it. Null when there is none, as for a run_skill step
    private async ValueTask<Result<JsonObject?>> Written(LaunchStep step, CancellationToken cancellationToken)
    {
        if (step.Node is not { } node || !WorkflowRunId.TryFrom(step.Run ?? string.Empty, out var id))
        {
            return Results.Success<JsonObject?>(value: null);
        }

        var run = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return NotThere(run.Error);
        }

        var revision = await workflows.GetRevision(run.Value.WorkflowId, run.Value.Revision, cancellationToken).ConfigureAwait(false);
        return revision.IsError ? NotThere(revision.Error) : Results.Success(revision.Value.Spec.Nodes.FirstOrDefault(n => string.Equals(n.Id.Value, node, StringComparison.Ordinal) && string.Equals(n.Type, "run_agent", StringComparison.Ordinal))?.Config);
    }

    private static Result<JsonObject?> NotThere(Error error) =>
        string.Equals(error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.GraphNotFound.Code, StringComparison.Ordinal)
            ? Results.Success<JsonObject?>(value: null)
            : error;

    private static CardResumeHold Hold(string note) => new(SindriErrors.WakeAgentUnreachable.With(note), note);
}
