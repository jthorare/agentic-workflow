using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Issue 6000: a board read and a card read ask for the runs of a few cards. The workflow-runs view holds every run ever made, so its rows are listed once and kept
/// while the view's mark stays the same. The tests count the listings; a write, and a write that lands while the rows are read, each cause one more.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class CardRunIndexTests
{
    private const string Card = "crd_0123";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_reads_of_an_unchanged_view_list_its_rows_once()
    {
        var views = new RunViews(Run(1, Card));
        var index = new CardRunIndex();

        var first = await index.Read(views, Token);
        var second = await index.Read(views, Token);

        Assert.Equal(1, views.Lists);
        Assert.Equal(["nightly@3:1"], first.Value.Of(Card).Select(static r => r.Id.Value), StringComparer.Ordinal);
        Assert.Equal(["nightly@3:1"], second.Value.Of(Card).Select(static r => r.Id.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_run_written_after_a_read_is_in_the_next_read()
    {
        var views = new RunViews(Run(1, Card));
        var index = new CardRunIndex();
        _ = await index.Read(views, Token);

        views.Put(Run(2, Card));
        var next = await index.Read(views, Token);

        Assert.Equal(2, views.Lists);
        Assert.Equal(["nightly@3:1", "nightly@3:2"], next.Value.Of(Card).Select(static r => r.Id.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Rows_that_changed_while_they_were_read_are_read_again()
    {
        var views = new RunViews(Run(1, Card));
        var index = new CardRunIndex();
        views.OnList = () => views.Put(Run(2, Card));   // a write lands after the mark was taken

        _ = await index.Read(views, Token);
        views.OnList = null;
        var next = await index.Read(views, Token);

        Assert.Equal(2, views.Lists);
        Assert.Equal(["nightly@3:1", "nightly@3:2"], next.Value.Of(Card).Select(static r => r.Id.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Test_runs_and_runs_bound_to_no_card_are_left_out()
    {
        var views = new RunViews(Run(1, Card), Run(2, Card) with { Mode = WorkflowRunMode.Test }, Run(3, card: null));

        var read = await new CardRunIndex().Read(views, Token);

        Assert.Equal(["nightly@3:1"], read.Value.Of(Card).Select(static r => r.Id.Value), StringComparer.Ordinal);
        Assert.Empty(read.Value.Of("crd_other"));
    }

    [Fact]
    public async Task A_failed_listing_is_the_reads_error_and_nothing_is_kept()
    {
        var views = new RunViews(Run(1, Card)) { Fails = true };
        var index = new CardRunIndex();

        var failed = await index.Read(views, Token);
        views.Fails = false;
        var next = await index.Read(views, Token);

        Assert.True(failed.IsError);
        Assert.Equal(["nightly@3:1"], next.Value.Of(Card).Select(static r => r.Id.Value), StringComparer.Ordinal);
    }

    private static WorkflowRunRow Run(int n, string? card)
    {
        var trigger = card is null ? """{"kind":"manual","payload":{}}""" : $$$"""{"kind":"manual","payload":{"cardId":"{{{card}}}"}}""";
        return new WorkflowRunRow(WorkflowRunId.From("nightly@3:" + n.ToString(CultureInfo.InvariantCulture)), WorkflowId.From("WF-00000000000000000000000000000001"), 3, trigger, "running",
            Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: n);
    }

    /// <summary>The workflow-runs view: its rows, a mark that moves with every write, and a count of the listings.</summary>
    private sealed class RunViews(params WorkflowRunRow[] seeded) : IViewReader
    {
        private readonly List<WorkflowRunRow> _rows = [.. seeded];

        public int Lists { get; private set; }

        public bool Fails { get; set; }

        public Action? OnList { get; set; }

        public void Put(WorkflowRunRow row) => _rows.Add(row);

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class
        {
            if (Fails)
            {
                return ValueTask.FromResult<Result<IReadOnlyList<TRow>>>(SindriErrors.ServiceFailed.With("the view can't be read"));
            }

            Lists++;
            IReadOnlyList<TRow> rows = [.. _rows.OfType<TRow>()];
            OnList?.Invoke();
            return ValueTask.FromResult(Results.Success(rows));
        }

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(string.Create(CultureInfo.InvariantCulture, $"{_rows.Count}:{_rows.Count}")));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
