using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Answering a waiting step's question (<see cref="RunDetailViewModel"/>, continued).</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The steps that wait for an answer, shown at the top of the page (issue 5901).</summary>
    public IReadOnlyList<NodeRunViewModel> Questions => [.. Groups.SelectMany(static g => g.Runs).Where(static r => r.HasQuestion)];

    /// <summary>True when a step waits for an answer.</summary>
    public bool HasQuestions => Questions.Count > 0;

    private NodeRunViewModel? Row(string node, int item) =>
        Groups.SelectMany(static g => g.Runs).FirstOrDefault(r => r.ItemIndex == item && string.Equals(r.Node, node, StringComparison.Ordinal));

    // why: every read of the run builds its rows again; a typed answer, and one on its way, stay while the step asks the same question (issue 5813)
    private void KeepAnswers(IReadOnlyList<NodeGroupViewModel> before)
    {
        foreach (var old in before.SelectMany(static g => g.Runs))
        {
            if (old.Question is { } asked && Row(old.Node, old.ItemIndex) is { } row && row.Question?.Ask == asked.Ask)
            {
                (row.AnswerDraft, row.IsAnswering) = (old.AnswerDraft, old.IsAnswering);
            }
        }
    }

    // sent once; a success reads the run again, a refusal shows the server's text
    private async Task AnswerNode(NodeRunViewModel node, string value, CancellationToken cancellationToken)
    {
        if (_url is not { } url || node.IsAnswering || node.Question is not { } question)
        {
            return;
        }

        var id = Id;
        node.IsAnswering = true;
        Note(string.Empty);
        try
        {
            var body = question.Choices?.Contains(value, StringComparer.Ordinal) == true ? new AnswerStepBody(Choice: value) : new AnswerStepBody(Text: value);
            var sent = await api.AnswerStep(url, id, node.Node, body with { Item = node.ItemIndex > 0 ? node.ItemIndex : null, Ask = question.Ask }, cancellationToken).ConfigureAwait(true);
            if (!string.Equals(Id, id, StringComparison.Ordinal))
            {
                return;   // another run is open now
            }

            if (sent.IsError)
            {
                Note(sent.Error.Message);
                return;
            }

            await Read(url, id, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            node.IsAnswering = false;
            Row(node.Node, node.ItemIndex)?.IsAnswering = false;   // a read on the way built the row again
        }
    }
}
