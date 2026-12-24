using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Items.Vocabulary;
using Aw.Sindri.Core.Requests;

namespace Aw.Sindri.Tests.Mate;

/// <summary>Requests, decisions and questions with fixed ids.</summary>
internal static class MatePending
{
    public static ItemId Item(int number) => ItemId.From("ITM-" + Hex(number));

    public static RequestFiled Filed(int number, ItemId? item = null) =>
        new(Command(number), RequestId.From("REQ-" + Hex(number)), DecisionId.From("DEC-" + Hex(number)), RequestKind.Note, item, Repo: null, "text");

    public static DecisionRecorded Decided(DecisionId decision) => new(Command(99), decision, DecisionOption.From("approve"), Note: null, "owner");

    public static ItemStateChanged Closed(ItemId item) => new(Command(98), item, ItemState.New, ItemState.Cancelled, 2, Reason: null);

    public static WorkflowQuestionPayload Question(WorkflowRunId run, string node) => new(run, NodeId.From(node), "which?", [], Default: null, TimeoutAt: null, "owner");

    private static CommandId Command(int number) => CommandId.From(Guid.ParseExact(Hex(number), "N"));

    private static string Hex(int number) => number.ToString("x32", CultureInfo.InvariantCulture);
}
