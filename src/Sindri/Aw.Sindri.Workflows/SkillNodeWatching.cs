using System.Text.Json.Nodes;
using Aw.Redaction;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// What 'WatchSkillNode' does (#4915): the watch of a 'run_skill' node's session, with its result file read at each settled turn end, as a recipe's skill Step was watched (<see cref="SkillStepWatching"/>).
/// A finished result or a block-author bug ends the watch with the outputs or the failure; a question, no result or an unreadable file is recorded once per turn end as 'launch.owner-waiting' (its text redacted)
/// and the watch goes on; the session's end reads the file one last time.
/// </summary>
/// <param name="sessions">The session's state.</param>
/// <param name="files">The hook markers.</param>
/// <param name="recorder">Records 'launch.owner-waiting'.</param>
/// <param name="options">The poll interval.</param>
/// <param name="clock">The time now.</param>
/// <param name="questions">Where a session's question is asked of the owner; null asks nothing.</param>
/// <param name="signals">Says when to close the session and continue on another agent. Null never does.</param>
internal sealed class SkillNodeWatching(IAgentSessions sessions, ILaunchFiles files, AgentLaunchRecorder recorder, AgentRuntimeOptions options, TimeProvider clock, AgentSwitchSignals? signals = null, IQuestionPort? questions = null)
{
    /// <summary>How old the owner's prompt must be before the watch says it was typed in the terminal: a reply Sindri types for the owner records its own text and author after it presses Enter, which takes seconds on a loaded computer.</summary>
    internal static readonly TimeSpan AnswerGrace = TimeSpan.FromSeconds(15);

    /// <summary>Waits for a finished result, a block-author bug or the session's end.</summary>
    /// <param name="watch">The skill launch.</param>
    /// <param name="heartbeat">Tells Temporal the watch is alive.</param>
    /// <param name="cancellationToken">Cancels the watch.</param>
    /// <returns>How it ended.</returns>
    public async Task<SkillNodeEnded> Watch(SkillWatch watch, Action heartbeat, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(watch);
        ArgumentNullException.ThrowIfNull(heartbeat);
        var id = LaunchId.From(watch.Launch);
        var seen = new Seen(watch, id, SkillLaunchEnv.ResultFileOf(watch.RunDirectory, id));
        var first = true;
        using var timer = new PeriodicTimer(options.PollInterval);
        while (true)
        {
            heartbeat();
            seen.OwnerPrompted = files.OwnerPromptedAt(id) ?? seen.OwnerPrompted;   // why: the session's end deletes the marker files
            var state = await Read(id, cancellationToken).ConfigureAwait(false);
            if (!state.IsLive)
            {
                var ended = first ? state with { FoundEnded = true } : state;
                return Ended(ended, FinalResult(watch, seen.ResultFile, seen.Handled, seen.OwnerPrompted), watch.Block, watch.Launch);
            }

            first = false;
            await Answered(seen, cancellationToken).ConfigureAwait(false);
            if ((await Switched(seen, state, cancellationToken).ConfigureAwait(false) ?? await Settled(seen, state, cancellationToken).ConfigureAwait(false)) is { } over)
            {
                return over;
            }

            _ = await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // why: the owner's prompt is the answer, so the card and the run stop waiting when the turn starts, not when it ends. It is told from the files, so a watch that started after the question was asked
    // closes it too; Close does nothing when this session has no open question (issue 5956)
    private async Task Answered(Seen seen, CancellationToken cancellationToken)
    {
        if (seen.OwnerPrompted is not { } prompt || prompt == seen.Answered || clock.GetUtcNow() - prompt < AnswerGrace || SkillResultFiles.Read(seen.ResultFile) is not { } file)
        {
            return;
        }

        if (Supersedes(prompt, file))
        {
            await Close(seen.Watch, seen.Launch, cancellationToken).ConfigureAwait(false);
        }

        seen.Answered = prompt;
    }

    // Whether the owner prompted the session after it wrote the file, or before it wrote any.
    private static bool Supersedes(DateTimeOffset? ownerPrompt, SkillResultFile? file) => ownerPrompt is { } prompt && (file is null || file.Modified <= prompt);

    // why: the reader is told of no prompt before the first handled turn end, since a finished result stands then; a question the owner already answered does not (issue 5956)
    private static SkillResultDecision Decide(SkillResultInput input, DateTimeOffset? ownerPrompt)
    {
        var decision = SkillResultReader.Decide(input);
        return decision.Reason == SkillWaitReason.Question && Supersedes(ownerPrompt, input.File)
            ? decision with { Kind = SkillResultKind.Working, Reason = null, Text = null, Report = null }
            : decision;
    }

    private async Task<AgentSessionState> Read(LaunchId launch, CancellationToken cancellationToken)
    {
        var state = await sessions.Watch(launch, cancellationToken).ConfigureAwait(false);
        return state.IsError
            ? throw new InvalidOperationException($"{state.Error.Code}: {state.Error.Message}")   // retried: the facts could not be read this time
            : state.Value;
    }

    // The watch's answer when the session has to be closed and continued on another agent; null while it goes on.
    private async Task<SkillNodeEnded?> Switched(Seen seen, AgentSessionState state, CancellationToken cancellationToken)
    {
        if (signals is null || await signals.Check(seen.Launch, cancellationToken).ConfigureAwait(false) is not { } why)
        {
            return null;
        }

        var written = FinalResult(seen.Watch, seen.ResultFile, seen.Handled, seen.OwnerPrompted);   // why: a finished result stands, whatever stopped the session
        return written.Kind is SkillResultKind.Complete or SkillResultKind.StepFailed
            ? Ended(state, written, seen.Watch.Block)
            : new SkillNodeEnded(new AgentSessionState(why), Outcome: null, Outputs: null, Failure: null);
    }

    // Reads the result file at a turn end that has settled; null while the session goes on.
    private async Task<SkillNodeEnded?> Settled(Seen seen, AgentSessionState state, CancellationToken cancellationToken)
    {
        if (files.TurnEndedAt(seen.Launch) is not { } turn || turn == seen.Handled || files.ToolRunning(seen.Launch) || clock.GetUtcNow() - turn < SkillStepWatching.Settle)
        {
            return null;
        }

        if (await TurnEnded(seen, turn, cancellationToken).ConfigureAwait(false) is { } decision)
        {
            return Ended(state, decision, seen.Watch.Block, seen.Watch.Launch);
        }

        seen.Handled = turn;
        return null;
    }

    // Re-read even a previously handled question, but never accept an answer superseded by the owner's prompt; a background task's notice supersedes nothing.
    private static SkillResultDecision FinalResult(SkillWatch watch, string resultFile, DateTimeOffset? handled, DateTimeOffset? ownerPrompt)
    {
        var file = SkillResultFiles.Read(resultFile);
        var prompt = handled is null || file is null ? null : ownerPrompt;   // why: as at a turn end, with none handled yet a prompt says nothing about the file
        return Decide(Input(watch, file, lastHandled: null, prompt), ownerPrompt);
    }

    // why: an agent that waits for its own background work has not stopped without a result, so the owner isn't asked; its next turn end is read as any other (issue 6198)
    private SkillResultDecision Own(LaunchId launch, SkillResultDecision decision)
    {
        if (!files.BackgroundRunning(launch) || (decision.Kind != SkillResultKind.Working && decision.Reason != SkillWaitReason.NoResult))
        {
            return decision;
        }

        if (decision.Kind == SkillResultKind.Working)
        {
            files.MarkOwnerWaiting(launch, waiting: false);   // the owner's prompt answered what the session had asked
        }

        return decision with { Kind = SkillResultKind.StillWaiting, Reason = null };
    }

    // One settled turn end: a finished result or a block-author bug ends the watch; a question or no result records 'launch.owner-waiting' once (redacted) and marks the launch waiting.
    private async Task<SkillResultDecision?> TurnEnded(Seen seen, DateTimeOffset turn, CancellationToken cancellationToken)
    {
        var (watch, resultFile, handled) = (seen.Watch, seen.ResultFile, seen.Handled);
        var id = seen.Launch;
        // why: with no turn end handled yet, the seed's own prompt is no news. After one, the owner's prompt says the file may be stale; a notice's does not, or a turn it started would hide a new file (issue 5956)
        var prompt = handled is null ? null : seen.OwnerPrompted;
        var file = SkillResultFiles.Read(resultFile);
        var decision = Own(id, Decide(Input(watch, file, handled, prompt), seen.OwnerPrompted));
        if (decision.Kind is SkillResultKind.Complete or SkillResultKind.StepFailed)
        {
            files.MarkOwnerWaiting(id, waiting: false);
            return decision;
        }

        // why: StillWaiting and Working leave the marker as it is: no finished result yet, and a session that asked still waits on its owner (#5028)
        if (decision.Kind != SkillResultKind.OwnerWaiting)
        {
            if (decision.Kind == SkillResultKind.Working)
            {
                await Prompted(seen, turn, cancellationToken).ConfigureAwait(false);
            }

            return null;
        }

        // why: a session that asked sits at its prompt by design; the marker keeps the idle sweep off it, and the node's bounded timeout still ends it
        files.MarkOwnerWaiting(id, waiting: true);
        if (decision.Reason is { } reason)
        {
            var text = decision.Text is { } question ? Redactor.Default.Scrub(question).Text : null;
            var detail = decision.Detail is { } d ? Redactor.Default.Scrub(d).Text : null;
            await recorder.OwnerWaiting(watch, new OwnerWaitingRow(reason, text, resultFile, detail, turn), cancellationToken).ConfigureAwait(false);
            if (reason == SkillWaitReason.Question && text is not null)
            {
                // why: a 'question' decision is read out of the file, so there is one
                await Ask(watch, id, text, file!.Modified, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    // why: a turn ran on the owner's prompt and left the file alone, so the owner answered in the terminal (issue 5895) and the question is over. The agent still stopped without
    // a result, which is a wait of its own with no question (GH-5917).
    private async Task Prompted(Seen seen, DateTimeOffset turn, CancellationToken cancellationToken)
    {
        files.MarkOwnerWaiting(seen.Launch, waiting: true);
        await Close(seen.Watch, seen.Launch, cancellationToken).ConfigureAwait(false);
        await recorder.OwnerWaiting(seen.Watch, new OwnerWaitingRow(SkillWaitReason.NoResult, Text: null, seen.ResultFile, Detail: null, turn), cancellationToken).ConfigureAwait(false);
    }

    // why: the question shows where an ask_owner one does (run page, Needs you, Home, 'sindri answer'); a failed write is retried with the activity
    private async Task Ask(SkillWatch watch, LaunchId launch, string question, DateTimeOffset written, CancellationToken cancellationToken)
    {
        if (questions is null || watch.Asks is not { } at)
        {
            return;
        }

        var ask = new QuestionAsk(at.Run, at.Node, question, [], Default: null, TimeoutAt: null) { Item = at.Item, Launch = launch, ResultWritten = written.ToUnixTimeMilliseconds() };
        var posted = await questions.Post(ask, cancellationToken).ConfigureAwait(false);
        if (posted.IsError)
        {
            throw new InvalidOperationException($"{posted.Error.Code}: {posted.Error.Message}");
        }
    }

    private async Task Close(SkillWatch watch, LaunchId launch, CancellationToken cancellationToken)
    {
        if (questions is null || watch.Asks is not { } at)
        {
            return;
        }

        var closed = await questions.Close(at.Run, at.Node, at.Item, launch, cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            throw new InvalidOperationException($"{closed.Error.Code}: {closed.Error.Message}");
        }
    }

    /// <summary>The watch's answer: a finished result's outcome and outputs by key, a block-author bug's failure, or the session's end alone.</summary>
    /// <param name="session">How the session stands.</param>
    /// <param name="decision">What the result file said.</param>
    /// <param name="block">The block, whose outputs the result's facts are named after.</param>
    /// <param name="launch">The launch a report is bound to.</param>
    /// <returns>The answer.</returns>
    internal static SkillNodeEnded Ended(AgentSessionState session, SkillResultDecision decision, SkillBlockManifest block, string? launch = null)
    {
        if (decision.Kind == SkillResultKind.StepFailed)
        {
            return new SkillNodeEnded(session, Outcome: null, Outputs: null, $"{decision.Error?.Code}: {decision.Detail}");
        }

        if (decision is not { Kind: SkillResultKind.Complete, Outcome: { } outcome })
        {
            var question = decision is { Reason: SkillWaitReason.Question, Text: { } asked } ? Redactor.Default.Scrub(asked).Text : null;
            return new SkillNodeEnded(session, Outcome: null, Outputs: null, Failure: null)
            {
                Question = question,
                LostDetail = session.EndedAs is AgentSessionEnd.Lost or AgentSessionEnd.Interrupted ? LostDetail(decision) : null,
            };
        }

        var outputs = new JsonObject();
        foreach (var output in block.Outputs)
        {
            var key = SkillDescriptors.FactKeyOf(block.Name, output.Key);
            outputs[output.Key] = key.IsSuccess && decision.Facts.TryGetValue(key.Value, out var value) ? Redactor.Default.Scrub(value).Text : null;
        }

        if (decision.Report is { } report)
        {
            // why: the host names the launch; the node run that stores this names the run and the step
            outputs["report"] = new JsonObject { ["kind"] = report.Kind, ["summary"] = Redactor.Default.Scrub(report.Summary).Text, ["launch"] = launch };
        }

        return new SkillNodeEnded(session, outcome, outputs.ToJsonString(), Failure: null);
    }

    private static string LostDetail(SkillResultDecision decision) => decision switch
    {
        { Reason: SkillWaitReason.Question, Text: { } text } => $"Answer the saved question: {Redactor.Default.Scrub(text).Text}",
        { Reason: SkillWaitReason.Unreadable } => $"Invalid result ({decision.Error?.Code}): {Redactor.Default.Scrub(decision.Detail ?? string.Empty).Text}",
        { Kind: SkillResultKind.Working } => "The result predates the latest prompt",
        _ => "No current result file was available",
    };

    // What one watch has read so far.
    private sealed class Seen(SkillWatch watch, LaunchId launch, string resultFile)
    {
        public SkillWatch Watch { get; } = watch;

        public LaunchId Launch { get; } = launch;

        public string ResultFile { get; } = resultFile;

        public DateTimeOffset? Handled { get; set; }

        // the owner's last prompt
        public DateTimeOffset? OwnerPrompted { get; set; }

        // the owner's prompt this watch has already looked at
        public DateTimeOffset? Answered { get; set; }
    }

    private static SkillResultInput Input(SkillWatch watch, SkillResultFile? file, DateTimeOffset? lastHandled, DateTimeOffset? lastPrompt) =>
        new(file, watch.Skill, watch.Block, watch.Started, lastHandled, static path => File.Exists(path) || Directory.Exists(path)) { LastPrompt = lastPrompt, ReportVersion = watch.ReportVersion };
}
