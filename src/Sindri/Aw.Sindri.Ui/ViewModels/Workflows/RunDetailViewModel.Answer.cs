using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Answering a waiting step's question (<see cref="RunDetailViewModel"/>, continued).</summary>
internal sealed partial class RunDetailViewModel
{
    /// <summary>The steps that wait for an answer, shown at the top of the page (issue 5901). One collection for the page's life: see <see cref="SyncQuestions"/>.</summary>
    public ObservableCollection<NodeRunViewModel> Questions { get; } = [];

    /// <summary>True when a step waits for an answer.</summary>
    public bool HasQuestions => Questions.Count > 0;

    // why: every read of the run builds its rows again, but a question's row stays while the step asks the same one, so the box someone types in keeps its text, caret and focus (issue 5901)
    private void SyncQuestions()
    {
        static bool Same(NodeRunViewModel a, NodeRunViewModel b) => a.ItemIndex == b.ItemIndex && a.Question?.Ask == b.Question?.Ask && string.Equals(a.Node, b.Node, StringComparison.Ordinal);

        List<NodeRunViewModel> asked = [.. Groups.SelectMany(static g => g.Runs).Where(static r => r.HasQuestion)];
        for (var i = Questions.Count - 1; i >= 0; i--)
        {
            if (!asked.Exists(a => Same(a, Questions[i])))
            {
                Questions.RemoveAt(i);
            }
        }

        for (var i = 0; i < asked.Count; i++)
        {
            if (!Questions.Any(q => Same(q, asked[i])))
            {
                Questions.Insert(Math.Min(i, Questions.Count), asked[i]);
            }
        }

        OnChanged(nameof(HasQuestions));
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
            var sent = await api.AnswerStep(url, id, node.Node, body with { Item = AnswerStepBody.LoopItem(node.ItemIndex), Ask = question.Ask }, cancellationToken).ConfigureAwait(true);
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
        }
    }
}
