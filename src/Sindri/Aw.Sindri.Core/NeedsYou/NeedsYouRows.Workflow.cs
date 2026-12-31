using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.OpenTargets;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.NeedsYou;

public static partial class NeedsYouRows
{
    private static readonly ActionId _markRunSeen = ActionId.From("MarkWorkflowRunSeen");

    /// <summary>The row for a graph 'notify' node's note: its one action dismisses it. It stays after its run finishes, until the owner opens the run or dismisses it (issue 5368).</summary>
    /// <param name="note">The 'workflow.notify' payload.</param>
    /// <param name="since">When the note was recorded.</param>
    /// <param name="scrubber">Scrubs the text.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> ForWorkflowNotify(WorkflowNotifyPayload note, DateTimeOffset since, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(scrubber);
        var cli = CliForm.Parse("sindri wf seen <run>").Bind(form => form.Fill("run", note.Run));
        if (cli.IsError)
        {
            return cli.Error;
        }

        return new NeedsYouRow(
            note.Waiting ? NeedsYouRowIds.WorkflowWaiting(note.Run, note.Node, note.Item) : NeedsYouRowIds.WorkflowNotify(note.Run, note.Node, note.Item),
            NeedsYouKind.WorkflowNotify,
            "workflow · note",
            new NeedsYouSubject(SubjectKind.WorkflowRun, RunSubject(note.Run)),
            Item: null,
            SafeText.Clean(scrubber, note.Title, TitleMax),
            SafeText.Clean(scrubber, note.Body ?? string.Empty, ReasonMax),
            Repo: null,
            Urgency.Pulse,
            since,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            _markRunSeen,
            [_markRunSeen],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.WorkflowRun(note.Run), "Open the run"));
    }

    /// <summary>The row for a live run that ended failed and is unseen: the run's id and the reason it failed, with a link that opens the run.</summary>
    /// <param name="run">The failed run.</param>
    /// <param name="scrubber">Scrubs the text.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> ForRunFailed(Graph.Runs.WorkflowRun run, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(scrubber);
        var cli = CliForm.Parse("sindri wf run-show <run>").Bind(form => form.Fill("run", run.Id));
        if (cli.IsError)
        {
            return cli.Error;
        }

        var slug = RunSlug(run.Id);
        return new NeedsYouRow(
            NeedsYouRowIds.RunFailed(run.Id),
            NeedsYouKind.RunFailed,
            "workflow · run failed",
            new NeedsYouSubject(SubjectKind.WorkflowRun, RunSubject(run.Id)),
            run.ItemId,
            SafeText.Clean(scrubber, $"Run of {slug} failed", TitleMax),
            SafeText.Clean(scrubber, run.Error ?? "The run failed.", ReasonMax),
            Repo: null,
            Urgency.Colour,
            run.EndedAt ?? run.StartedAt,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: null,
            [],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.WorkflowRun(run.Id), "Open the run"));
    }

    private static string RunSlug(WorkflowRunId run) => run.Value[..run.Value.IndexOf('@', StringComparison.Ordinal)];

    /// <summary>The subject id of a run's rows: the run id with its '@' written as '.', because a subject id holds no '@'. A slug holds no '.', so the result stays unique and the mapping reverses.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The subject id, for example 'nightly.3:12'.</returns>
    public static SubjectId RunSubject(WorkflowRunId run) => SubjectId.From(run.Value.Replace('@', '.'));

    /// <summary>The workflow run id encoded in <paramref name="subject"/> (the inverse of <see cref="RunSubject"/>).</summary>
    /// <param name="subject">The subject id, for example 'nightly.3:12'.</param>
    /// <param name="run">The decoded run id when valid.</param>
    /// <returns>True when <paramref name="subject"/> decodes to a valid workflow run id.</returns>
    public static bool TryWorkflowRun(SubjectId subject, out WorkflowRunId run) =>
        WorkflowRunId.TryFrom(subject.Value.Replace('.', '@'), out run);
}
