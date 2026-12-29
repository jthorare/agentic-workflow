using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Interpolation;
using Aw.Sindri.Core.Graph.Ops;
using Aw.Sindri.Core.Graph.Schedule;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Graph.Ops;

/// <summary>The 'board-auto-fill' starter template: validates cleanly and moves the oldest movable Backlog card forward when busy cards are below target concurrency.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardAutoFillTests
{
    private const string TemplateName = "board-auto-fill";
    private const string BoardPlaceholder = "REPLACE_BOARD_ID";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GraphValidator RealValidator() => GraphFixtures.Validator(
        blocks: GraphBlockRegistry.Standard(
            new BlockFakes.RecordingNotifyPort(),
            new BlockFakes.ScriptedModelPort("{}"),
            more: [new BoardListCardsBlock(views: null!, ledger: null!, progress: null!), .. GraphBlockRegistry.BoardWriteBlocks(new FakeBoardWritePort())]).Types,
        cron: (cron, zone) => CronExpression.TryParse(cron, zone, out _, out var problem) ? null : problem,
        condition: text => ConditionExpression.TryParse(text, out var expression, out var error) ? new ConditionParse(Error: null, expression!.References) : new ConditionParse(error, []));

    [Fact]
    public void Board_auto_fill_template_validates_in_draft_and_activate_modes()
    {
        var template = GraphTemplates.Find(TemplateName);

        Assert.NotNull(template);
        Assert.Equal("one-per-workflow", template.Spec.Concurrency);
        Assert.Contains(BoardPlaceholder, template.Description, StringComparison.Ordinal);

        var draft = RealValidator().Validate(template.Spec, GraphMode.Draft);
        var activate = RealValidator().Validate(template.Spec, GraphMode.Activate);
        Assert.True(draft.Passed, string.Join("; ", draft.Blocking));
        Assert.True(activate.Passed, string.Join("; ", activate.Blocking));

        var expectedZone = TimeZoneInfo.Local.HasIanaId ? TimeZoneInfo.Local.Id : "UTC";
        var tick = Assert.Single(template.Spec.Nodes, static n => n.Type == "schedule");
        Assert.Equal(expectedZone, tick.Config["timezone"]!.GetValue<string>());
    }

    [Fact]
    public async Task Moves_the_oldest_movable_backlog_card_when_busy_count_is_below_target()
    {
        var rig = await BoardRig.Create();
        _ = await rig.AddCard("In Progress", "Already working", "busy-1");
        var oldest = await rig.AddCard("Backlog", "First in queue", "q-1");
        _ = await rig.AddCard("Backlog", "Second in queue", "q-2");

        var spec = ConfigureBoard(TemplateSpec(), rig.BoardId);
        var walked = await rig.Walk(spec);

        Assert.True(walked["room"]!["result"]!.GetValue<bool>());
        var moved = Assert.Single(rig.Port.Moves);
        Assert.Equal(new BoardCardToMove(oldest, "In Progress"), moved);
    }

    [Fact]
    public async Task Does_not_move_when_busy_cards_reach_target_concurrency_including_hands_off_cards()
    {
        var rig = await BoardRig.Create();
        _ = await rig.AddCard("In Progress", "Busy 1", "b-1");
        _ = await rig.AddCard("In Progress", "Busy 2", "b-2");
        _ = await rig.AddCard("In Progress", "Busy 3 (hands-off)", "b-3", handsOff: true);
        _ = await rig.AddCard("Backlog", "Waiting", "q-1");

        var spec = ConfigureBoard(TemplateSpec(), rig.BoardId);
        var walked = await rig.Walk(spec);

        Assert.False(walked["room"]!["result"]!.GetValue<bool>());
        Assert.Empty(rig.Port.Moves);
    }

    [Fact]
    public async Task Skips_hands_off_backlog_cards_and_moves_the_next_movable_card()
    {
        var rig = await BoardRig.Create();
        _ = await rig.AddCard("Backlog", "Owner reserved", "q-1", handsOff: true);
        var next = await rig.AddCard("Backlog", "Ready for agent", "q-2");

        var spec = ConfigureBoard(TemplateSpec(), rig.BoardId);
        var walked = await rig.Walk(spec);

        Assert.True(walked["room"]!["result"]!.GetValue<bool>());
        var moved = Assert.Single(rig.Port.Moves);
        Assert.Equal(new BoardCardToMove(next, "In Progress"), moved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Moves_nothing_when_backlog_is_empty_or_only_hands_off(bool addHandsOffCard)
    {
        var rig = await BoardRig.Create();
        if (addHandsOffCard)
        {
            _ = await rig.AddCard("Backlog", "Owner reserved", "q-1", handsOff: true);
        }

        var spec = ConfigureBoard(TemplateSpec(), rig.BoardId);
        var walked = await rig.Walk(spec);

        Assert.False(walked["room"]!["result"]!.GetValue<bool>());
        Assert.Empty(rig.Port.Moves);
    }

    [Fact]
    public async Task Supports_custom_busy_columns_target_column_and_concurrency_via_apply_ops()
    {
        var rig = await BoardRig.Create();
        _ = await rig.AddCard("In Progress", "Active", "b-1");
        _ = await rig.AddCard("Drafts", "Draft PR", "b-2");
        var waiting = await rig.AddCard("Backlog", "Next up", "q-1");

        var validator = RealValidator();
        var edited = GraphOps.Apply(TemplateSpec(), baseRevision: 1, currentRevision: 1, [
            new SetConfigOp(NodeId.From("busy"), "board", JsonValue.Create(rig.BoardId.Value)),
            new SetConfigOp(NodeId.From("busy"), "columns", new JsonArray("In Progress", "Drafts")),
            new SetConfigOp(NodeId.From("backlog"), "board", JsonValue.Create(rig.BoardId.Value)),
            new SetConfigOp(NodeId.From("room"), "when", JsonValue.Create("busy.count < 2 and exists(backlog.firstCardId)")),
            new SetConfigOp(NodeId.From("move"), "column", JsonValue.Create("In Progress")),
        ], validator);
        Assert.True(edited.IsSuccess, edited.IsError ? edited.Error.ToString() : null);
        Assert.True(validator.Validate(edited.Value, GraphMode.Activate).Passed);

        // 1 in In Progress + 1 in Drafts == 2 -> at cap, moves nothing
        var atCap = await rig.Walk(edited.Value);
        Assert.False(atCap["room"]!["result"]!.GetValue<bool>());
        Assert.Empty(rig.Port.Moves);

        // raise target concurrency to 3 -> now 2 < 3, moves the Backlog card
        var raised = GraphOps.Apply(edited.Value, baseRevision: 2, currentRevision: 2, [
            new SetConfigOp(NodeId.From("room"), "when", JsonValue.Create("busy.count < 3 and exists(backlog.firstCardId)")),
        ], validator);
        Assert.True(raised.IsSuccess);
        var withRoom = await rig.Walk(raised.Value);
        Assert.True(withRoom["room"]!["result"]!.GetValue<bool>());
        Assert.Equal(new BoardCardToMove(waiting, "In Progress"), Assert.Single(rig.Port.Moves));
    }

    private static GraphSpec TemplateSpec()
    {
        var template = GraphTemplates.Find(TemplateName);
        Assert.NotNull(template);
        return template.Spec;
    }

    private static GraphSpec ConfigureBoard(GraphSpec spec, BoardId board)
    {
        var applied = GraphOps.Apply(spec, baseRevision: 1, currentRevision: 1, [
            new SetConfigOp(NodeId.From("busy"), "board", JsonValue.Create(board.Value)),
            new SetConfigOp(NodeId.From("backlog"), "board", JsonValue.Create(board.Value)),
        ], RealValidator());
        Assert.True(applied.IsSuccess, applied.IsError ? applied.Error.ToString() : null);
        return applied.Value;
    }

    private sealed class BoardRig
    {
        private readonly ViewsHarness _views;

        private BoardRig(ViewsHarness views, FakeBoardWritePort port, BoardId boardId)
        {
            _views = views;
            Port = port;
            BoardId = boardId;
        }

        public FakeBoardWritePort Port { get; }

        public BoardId BoardId { get; }

        public static async Task<BoardRig> Create()
        {
            var views = new ViewsHarness();
            var port = new FakeBoardWritePort();
            var made = (await port.CreateBoard(new BoardToCreate("Work", Repo: "owner/app"), Token)).Value;
            await views.Fold(EventTypes.BoardCreated, new BoardCreated(made.BoardId, made.Name, DefaultBoard.Columns, made.Repo));
            return new BoardRig(views, port, made.BoardId);
        }

        public async Task<BoardCardId> AddCard(string column, string title, string localKey, bool handsOff = false)
        {
            _views.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
            var made = (await Port.UpsertCard(new BoardCardToUpsert(BoardId, title, Column: column, LocalKey: localKey), Token)).Value;
            await _views.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(made.CardId, BoardId, made.Column, title, IssueKey: null, PrimaryPr: null));
            if (handsOff)
            {
                Port.SetHandsOff(made.CardId, handsOff: true);
                await _views.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(made.CardId, HandsOff: true, Version: 2));
            }

            return made.CardId;
        }

        public async Task<Dictionary<string, JsonObject>> Walk(GraphSpec spec)
        {
            var blocks = Blocks();
            var values = InitialValues();
            var outputs = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            var nodes = spec.Nodes.ToDictionary(static n => n.Id.Value, StringComparer.Ordinal);
            var current = spec.Nodes.Single(n => blocks[n.Type].IsTrigger);

            while (current is not null)
            {
                var ran = await ExecuteNode(blocks[current.Type], current, values);
                outputs[current.Id.Value] = RecordOutputs(current.Id.Value, ran.Outputs, values);
                current = NextNode(spec, nodes, current.Id.Value, ran.Branches ?? ["out"]);
            }

            return outputs;
        }

        private Dictionary<string, IGraphBlock> Blocks() => new(StringComparer.Ordinal)
        {
            ["schedule"] = new ScheduleBlock(),
            ["board_list_cards"] = new BoardListCardsBlock(_views.Views, _views.Slice.Store, _views.Progress),
            ["condition"] = new ConditionBlock(),
            ["board_card_move"] = new BoardCardMoveBlock(Port),
        };

        private static Dictionary<string, JsonNode?> InitialValues() => new(StringComparer.Ordinal)
        {
            ["trigger.scheduledFor"] = JsonValue.Create("2026-12-29T12:00:00Z"),
            ["trigger.localDate"] = JsonValue.Create("2026-12-29"),
            ["trigger.weekday"] = JsonValue.Create("Tuesday"),
        };

        private static async Task<BlockResult> ExecuteNode(IGraphBlock block, GraphNode node, Dictionary<string, JsonNode?> values)
        {
            var rendered = Interpolate(node.Config, reference => values.GetValueOrDefault(reference));
            var context = new BlockContext(WorkflowRunId.From("board-auto-fill@1:1"), node.Id, rendered, (JsonObject)node.Config.DeepClone(), reference => values.GetValueOrDefault(reference)?.DeepClone());
            var ran = await block.Execute(context, Token);
            Assert.True(ran.IsSuccess, $"{node.Id.Value}: {(ran.IsError ? ran.Error.ToString() : string.Empty)}");
            return ran.Value;
        }

        private static JsonObject RecordOutputs(string nodeId, IReadOnlyDictionary<string, JsonNode?> stepOutputs, Dictionary<string, JsonNode?> values)
        {
            var bag = new JsonObject();
            foreach (var (key, value) in stepOutputs)
            {
                bag[key] = value?.DeepClone();
                values[$"{nodeId}.{key}"] = value?.DeepClone();
            }

            return bag;
        }

        private static GraphNode? NextNode(GraphSpec spec, Dictionary<string, GraphNode> nodes, string fromId, IReadOnlyList<string> taken)
        {
            var edge = spec.Edges.FirstOrDefault(e => string.Equals(e.From.Value, fromId, StringComparison.Ordinal) && taken.Contains(e.Output ?? "out", StringComparer.Ordinal));
            return edge is null ? null : nodes[edge.To.Value];
        }

        private static JsonObject Interpolate(JsonObject config, Func<string, JsonNode?> lookup)
        {
            var copy = new JsonObject();
            foreach (var (key, value) in config)
            {
                copy[key] = value is JsonValue v && v.TryGetValue<string>(out var text)
                    ? Template.Render(text, lookup)
                    : value?.DeepClone();
            }

            return copy;
        }
    }
}
