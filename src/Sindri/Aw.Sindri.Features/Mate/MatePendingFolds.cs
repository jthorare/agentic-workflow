using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Requests and questions that wait for the owner, card or not, by the rules of the Needs-you list: one opens an event, and an answer, a decision, a closed item or
/// an ended node or run takes it back before delivery. No resolution is an event of its own.
/// </summary>
internal static class MatePendingFolds
{
    internal static string RunKey(WorkflowRunId run) => "run:" + run.Value;

    internal static Error? Filed(MateScanFold fold) => fold.With<RequestFiled>(static (p, f) =>
        f.Offer(MateEventKind.DecisionOpened, card: null, p.Decision.Value, closes: (DecisionKey(p.Decision), p.Item is { } item ? ItemKey(item) : null)));

    internal static Error? Decided(MateScanFold fold) =>
        fold.With<DecisionRecorded>(static (p, f) => f.Index.Withdraw(DecisionKey(p.Decision)));

    internal static Error? ItemChanged(MateScanFold fold) => fold.With<ItemStateChanged>(static (p, f) =>
    {
        if (ItemStates.IsClosed(p.To))
        {
            f.Index.Withdraw(ItemKey(p.Item));
        }
    });

    internal static Error? Asked(MateScanFold fold) => fold.With<WorkflowQuestionPayload>(static (p, f) =>
    {
        var key = AskKey(p.Run, p.Node, p.Item);
        f.Index.Withdraw(key);
        f.Offer(MateEventKind.AskOpened, card: null, p.Run.Value, p.Item is { } item ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.Node.Value}:{item}") : p.Node.Value, (key, RunKey(p.Run)));
    });

    internal static Error? Answered(MateScanFold fold) =>
        fold.With<WorkflowAnsweredPayload>(static (p, f) => f.Index.Withdraw(AskKey(p.Run, p.Node, p.Item)));

    internal static Error? NodeFinished(MateScanFold fold) =>
        fold.With<WorkflowNodeFinishedPayload>(static (p, f) => f.Index.Withdraw(AskKey(p.RunId, p.NodeId, p.ItemIndex > 0 ? p.ItemIndex : null)));

    internal static Error? NodeFailed(MateScanFold fold) =>
        fold.With<WorkflowNodeFailedPayload>(static (p, f) => f.Index.Withdraw(AskKey(p.RunId, p.NodeId, p.ItemIndex > 0 ? p.ItemIndex : null)));

    private static string DecisionKey(DecisionId decision) => "decision:" + decision.Value;

    private static string ItemKey(ItemId item) => "item:" + item.Value;

    private static string AskKey(WorkflowRunId run, NodeId node, int? item) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ask:{run.Value}:{node.Value}:{item}");
}
