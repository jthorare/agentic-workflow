using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.OpenTargets;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.NeedsYou;

public static partial class NeedsYouRows
{
    /// <summary>
    /// The row for an 'ask_owner' node's question: it takes a text answer and waits until the question is answered, its node ends or its run ends.
    /// It carries the choices as a list; its reason names the workflow, lists them and, when the node has a deadline and a default, what it answers if nobody does.
    /// </summary>
    /// <param name="question">The 'workflow.question' payload.</param>
    /// <param name="since">When the question was recorded.</param>
    /// <param name="scrubber">Scrubs the text.</param>
    /// <returns>The row.</returns>
    public static Result<NeedsYouRow> ForWorkflowQuestion(WorkflowQuestionPayload question, DateTimeOffset since, ITextScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(scrubber);
        var cli = AnswerForm(question);
        if (cli.IsError)
        {
            return cli.Error;
        }

        var reason = QuestionReason(question);
        return new NeedsYouRow(
            NeedsYouRowIds.WorkflowQuestion(question.Run, question.Node, question.Item),
            NeedsYouKind.Question,
            "workflow · question",
            new NeedsYouSubject(SubjectKind.WorkflowRun, RunSubject(question.Run)),
            Item: null,
            SafeText.Clean(scrubber, question.Question, TitleMax),
            SafeText.Clean(scrubber, reason, ReasonMax),
            Repo: null,
            Urgency.Colour,
            since,
            RecordedOnly: false,
            Notice: null,
            AnswerKind.Text,
            PrimaryAction: null,
            [],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.WorkflowRun(question.Run), "Answer the question"))
        {
            Choices = question.Choices.Count == 0 ? null : [.. question.Choices.Select(choice => SafeText.Clean(scrubber, choice, TitleMax))],
        };
    }

    private static string QuestionReason(WorkflowQuestionPayload question)
    {
        var workflow = question.Run.Value[..question.Run.Value.IndexOf('@', StringComparison.Ordinal)];
        var reason = new List<string> { $"The workflow {workflow} asks" + (question.Item is { } item ? $" about item {item.ToString(System.Globalization.CultureInfo.InvariantCulture)}." : ".") };
        if (question.Choices.Count > 0)
        {
            reason.Add("Choices: " + string.Join(", ", question.Choices) + (question.FreeText ? ", or your own words." : "."));
        }

        if (question.TimeoutAt is { } deadline)
        {
            reason.Add($"If nobody answers by {deadline.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)} UTC it " + (question.Default is { } fallback ? $"answers '{fallback}'." : "answers with nothing."));
        }

        return string.Join(' ', reason);
    }

    // why: a run id and a node id are always safe on a command line (their shapes allow only what Fill allows), so the command names the real ones
    private static Result<CliForm> AnswerForm(WorkflowQuestionPayload question)
    {
        var form = CliForm.Parse(question.Item is null ? "sindri answer <run>/<node> [--text <text>] [--choice <choice>]" : "sindri answer <run>/<node> --item <item> [--text <text>] [--choice <choice>]");
        var filled = form.IsError ? form : form.Value.Fill("run", question.Run);
        return filled.IsError ? filled : filled.Value.Fill("node", question.Node);
    }
}
