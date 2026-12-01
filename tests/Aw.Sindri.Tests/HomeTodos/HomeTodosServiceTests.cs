using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Todos;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.HomeTodos;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeTodos;

/// <summary>
/// The 'home-todos' collector (home spec §3.2 'todo-due', E1): an open todo due today or earlier raises one 'home.row.raised' of kind todo-due; checking it off
/// clears the row; a todo due tomorrow raises nothing.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeTodosServiceTests
{
    private static readonly TodoId _first = TodoId.From("td_00000000000000000000000001");

    private readonly SliceHarness _h = new();
    private readonly FakeTodoView _todos = new();
    private readonly InMemoryHomeView _view = new();
    private readonly HomeTodosService _service;
    private LeaseGrant? _grant;
    private long _projected;

    public HomeTodosServiceTests()
    {
        _service = new HomeTodosService(_todos, _view, new HomeRowWriter(_h.Store, _h.Events), _h.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Todo_due_today_raises_one_row_and_check_off_clears_it()
    {
        _todos.Rows = [Todo(_first, Today())];

        var first = await Tick();
        var second = await Tick();

        var raised = Assert.Single(await Events());
        Assert.Equal(EventTypes.HomeRowRaised, raised.Envelope.Type);
        var row = _h.Events.Payload<HomeRowRaised>(raised).Value.Row;
        Assert.Equal((HomeKind.TodoDue, HomeTodoRows.IdOf(_first), "due"), (row.Kind, row.Id, row.Facts.First(static f => f.Kind == HomeFactKind.Why).Text));
        Assert.Equal(["check-off", "change-due"], row.Actions);
        Assert.Equal(3, row.Rank.Weight);
        Assert.False(first.Value.Idle);
        Assert.True(second.Value.Idle);

        _todos.Rows = [Todo(_first, Today()) with { DoneAt = _h.Clock.GetUtcNow() }];
        _ = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised, EventTypes.HomeRowCleared], [.. (await Events()).Select(static e => e.Envelope.Type)]);
        Assert.Null((await _view.Get(HomeTodoRows.IdOf(_first), Token)).Value);
    }

    [Fact]
    public async Task Todo_due_tomorrow_makes_no_row()
    {
        _todos.Rows = [Todo(_first, Today().AddDays(1))];

        var pass = await Tick();

        Assert.True(pass.Value.Idle);
        Assert.Empty(await Events());
    }

    private static TodoRow Todo(TodoId id, DateOnly due) =>
        new(id, "reply to Sam", due, Links: [], KnownInstants.Epoch, "human:ui", AddedVia: null, DoneAt: null, Removed: false, RemovedAt: null, RemovedBy: null, LastLineHash: null, Version: 1, "human:ui", LastVia: null, Conflict: null, PickedConflict: null, Sequence: 1);

    private DateOnly Today() => DateOnly.FromDateTime(_h.Clock.GetLocalNow().DateTime);

    // One pass a minute after the last, then the projector's fold of what it wrote (the real view folds the same events).
    private async Task<Result<ScheduledResult>> Tick()
    {
        _grant ??= await _h.HoldLease();
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        var result = await _service.Run(new ScheduledRun(_grant, _h.Clock.GetUtcNow()), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        foreach (var recorded in await Events(after: _projected))
        {
            switch (recorded.Envelope.Type)
            {
                case EventTypes.HomeRowRaised:
                    _view.Put(_h.Events.Payload<HomeRowRaised>(recorded).Value.Row);
                    break;
                case EventTypes.HomeRowCleared:
                    _view.Remove(_h.Events.Payload<HomeRowCleared>(recorded).Value.Id);
                    break;
                default:
                    break;
            }

            _projected = recorded.Sequence;
        }

        return result;
    }

    private async Task<IReadOnlyList<LedgerEvent>> Events(long after = 0) =>
        [.. (await _h.Store.ReadAfter(after, 1000, Token)).Value.Where(static e => e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];

    // The 'todo' view as a list the test sets; only List is read.
    private sealed class FakeTodoView : IViewReader
    {
        public IReadOnlyList<TodoRow> Rows { get; set; } = [];

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class =>
            ValueTask.FromResult(Results.Success((IReadOnlyList<TRow>)[.. Rows.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
