using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

internal sealed partial class GraphIterationWorkflow
{
    private void RestoreBatch(GraphIterationInput input)
    {
        if (input.Checkpoint is { } saved)
        {
            Agents.Restore(saved.Agents);
            (_spent, _skipped) = (saved.Tokens, saved.Skipped);
            foreach (var answer in saved.Answers)
            {
                _answers[(answer.Node, answer.Item)] = answer;
            }
        }
    }

    private void RestoreItem(GraphIterationInput input, int item, HashSet<NodeId> decided, Dictionary<NodeId, IReadOnlyList<string>> taken)
    {
        if (input.Checkpoint is { } saved && saved.Agents.Turn.PendingSwitch.ItemIndex == item)
        {
            foreach (var step in saved.Decided)
            {
                var id = NodeId.From(step.Node);
                _ = decided.Add(id);
                taken[id] = step.Taken;
            }
        }

        Agents.Restart = state =>
        {
            var steps = decided.Select(id => new GraphRestoredNode(id.Value, taken.GetValueOrDefault(id) ?? [])).ToArray();
            var next = input with { Checkpoint = new WalkCheckpoint(state, steps, _spent, _budget, [.. _answers.Values], _skipped) };
            throw Workflow.CreateContinueAsNewException((GraphIterationWorkflow workflow) => workflow.RunAsync(next));
        };
    }

    private async Task<bool> AskQuota(Core.Graph.Blocks.QuestionAsk ask)
    {
        var key = (ask.Node.Value, _item);
        if (_answers.ContainsKey(key))
        {
            return false;
        }

        _asking = key;
        _choices = ask.Choices;
        _freeText = false;
        try
        {
            await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.AskQuotaAsync(ask), GraphActivityOptions.Write).ConfigureAwait(true);
            await Workflow.WaitConditionAsync(() => _answers.ContainsKey(key)).ConfigureAwait(true);
            return string.Equals(_answers[key].Choice ?? _answers[key].Text, "Retry", StringComparison.Ordinal);
        }
        finally
        {
            _asking = null;
        }
    }
}
