using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>Answering a waiting step's question (<see cref="RunDetailViewModel"/>, continued).</summary>
internal sealed partial class RunDetailViewModel
{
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
        }
    }
}
