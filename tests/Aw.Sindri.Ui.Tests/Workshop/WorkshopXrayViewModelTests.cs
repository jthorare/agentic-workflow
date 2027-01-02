using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Workshop;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Unit tests for <see cref="WorkshopXrayViewModel"/> and <see cref="WorkshopXrayRow"/> (row 122).</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopXrayViewModelTests
{
    private static readonly Uri _apiUrl = new("http://127.0.0.1:7410/");

    [Fact]
    public async Task Offline_shows_clear_empty_state_without_calling_api()
    {
        var api = new FakeSindriApi();
        var vm = new WorkshopXrayViewModel(api, static () => null);

        await vm.Toggle(TestContext.Current.CancellationToken);

        Assert.True(vm.IsOpen);
        Assert.True(vm.IsPinned);
        Assert.True(vm.HasEmptyState);
        Assert.Equal(Labels.WorkshopXrayOffline, vm.StatusText);
        Assert.Empty(vm.Entries);
        Assert.Empty(api.WorkshopCallLog);
    }

    [Fact]
    public async Task No_active_workshop_run_prompts_to_start_a_run()
    {
        var api = new FakeSindriApi
        {
            WorkshopRuns =
            [
                new WorkshopRunView("run-stopped", "demo", "/work/demo", "stopped", Detail: null, Url: null, A.Noon, A.Noon, []),
            ],
        };
        var vm = new WorkshopXrayViewModel(api, static () => _apiUrl);

        await vm.SetHeld(held: true, TestContext.Current.CancellationToken);

        Assert.True(vm.IsOpen);
        Assert.True(vm.IsHeld);
        Assert.True(vm.HasEmptyState);
        Assert.Equal(Labels.WorkshopXrayNoRun, vm.StatusText);
        Assert.Equal(["runs"], api.WorkshopCallLog);
    }

    [Fact]
    public async Task Active_run_with_no_traces_shows_waiting_for_otlp_message()
    {
        var api = new FakeSindriApi
        {
            WorkshopRuns =
            [
                new WorkshopRunView("run-1", "demo", "/work/demo", "ready", Detail: null, "http://127.0.0.1:5173/", A.Noon, EndedAt: null, [])
                {
                    FrontDoorUrl = "http://localhost:4101",
                    OtelEndpoint = "http://127.0.0.1:4102",
                },
            ],
            WorkshopXray = new WorkshopXrayView("run-1", "http://localhost:4101", "http://127.0.0.1:4102", SpanCount: 0, []),
        };
        var vm = new WorkshopXrayViewModel(api, static () => _apiUrl, static () => "http://localhost:5173/");

        await vm.Toggle(TestContext.Current.CancellationToken);

        Assert.Equal("run-1", vm.ActiveRunId);
        Assert.Equal("OTLP http://127.0.0.1:4102", vm.EndpointLine);
        Assert.Equal(Labels.WorkshopXrayNoTraces, vm.StatusText);
        Assert.True(vm.HasEmptyState);
        Assert.Equal(["runs", "xray run-1"], api.WorkshopCallLog);
    }

    [Fact]
    public void Fenced_trace_fields_render_as_plain_text_without_decoding_unfenced_values()
    {
        static string Fence(string value) => $"<untrusted source=\"sindri:workshop\">{value}</untrusted>";
        var entry = new WorkshopXrayEntryView(Fence("GET"), Fence("/orders?a=1&amp;b=2"), 200, 14, TraceId: null,
            Fence("src/orders.cs"), 42, Fence("List\n"), [Fence("SELECT ? WHERE id &lt; ?"), "SELECT '&amp;'"]);

        var row = WorkshopXrayRow.From(entry);

        Assert.Equal("GET /orders?a=1&b=2 · 200 · 14 ms", row.HeaderText);
        Assert.Equal("src/orders.cs:42 · List", row.HandlerText);
        Assert.Equal(["SELECT ? WHERE id < ?", "SELECT '&amp;'"], row.SqlQueries);
    }

    [Theory]
    [InlineData(0, "1 HTTP request")]
    [InlineData(1, "1 HTTP request · 1 span")]
    [InlineData(5, "1 HTTP request · 5 spans")]
    public async Task Front_door_requests_show_the_http_count_and_any_reported_spans(int spanCount, string expected)
    {
        var api = new FakeSindriApi
        {
            WorkshopRuns = [new WorkshopRunView("run-1", "demo", "/work/demo", "ready", Detail: null, Url: null, A.Noon, EndedAt: null, [])],
            WorkshopXray = new WorkshopXrayView("run-1", "http://localhost:4101", "http://127.0.0.1:54102", spanCount,
                [new WorkshopXrayEntryView("GET", "/orders", 200, 14, TraceId: null, HandlerFile: null, HandlerLine: null, HandlerFunction: null, [])]),
        };
        var vm = new WorkshopXrayViewModel(api, static () => _apiUrl);

        await vm.Toggle(TestContext.Current.CancellationToken);

        Assert.Equal(expected, vm.StatusText);
    }

    [Fact]
    public async Task Correlated_entries_format_http_handler_sql_and_strip_untrusted_control_chars()
    {
        var api = new FakeSindriApi
        {
            WorkshopRuns =
            [
                new WorkshopRunView("run-other", "other", "/work/other", "ready", Detail: null, "http://127.0.0.1:3000/", A.Noon, EndedAt: null, []),
                new WorkshopRunView("run-match", "demo", "/work/demo", "ready", Detail: null, "http://127.0.0.1:5173/", A.Noon, EndedAt: null, []) { FrontDoorUrl = "http://localhost:4200", OtelEndpoint = "http://127.0.0.1:4201" },
            ],
            WorkshopXray = new WorkshopXrayView("run-match", "http://localhost:4200", "http://127.0.0.1:4201", SpanCount: 3,
                [new WorkshopXrayEntryView("GET", "/orders/42\r\n\u001b[31m", 200, 42, "0af7651916cd43dd8448eb211c80319c", "src/orders/handler.ts\t", 88, "getOrder\n", ["SELECT * FROM orders WHERE id = ?\0"])]),
        };
        var vm = new WorkshopXrayViewModel(api, static () => _apiUrl, static () => "http://localhost:4200/orders/42");

        await vm.SetHeld(held: true, TestContext.Current.CancellationToken);

        Assert.Equal(("run-match", true, false, "1 trace · 3 spans"), (vm.ActiveRunId, vm.HasEntries, vm.HasEmptyState, vm.StatusText));
        var row = Assert.Single(vm.Entries);
        Assert.Equal("GET /orders/42[31m · 200 · 42 ms", row.HeaderText);
        Assert.Equal("src/orders/handler.ts:88 · getOrder", row.HandlerText);
        Assert.Equal(["SELECT * FROM orders WHERE id = ?"], row.SqlQueries);

        await vm.SetHeld(held: false, TestContext.Current.CancellationToken);
        Assert.False(vm.IsOpen);
    }

    [Fact]
    public async Task Toggle_and_close_preserve_pinned_accessibility_parity()
    {
        var api = new FakeSindriApi
        {
            WorkshopRuns = [new WorkshopRunView("run-1", "demo", "/work/demo", "ready", Detail: null, "http://127.0.0.1:5173/", A.Noon, EndedAt: null, [])],
            WorkshopXray = new Error("SND-UI-002", ErrorKind.Unavailable, "offline"),
        };
        var vm = new WorkshopXrayViewModel(api, static () => _apiUrl);

        await vm.Toggle(TestContext.Current.CancellationToken);
        Assert.True(vm.IsOpen);
        Assert.True(vm.IsPinned);
        Assert.Equal(Labels.WorkshopXrayOffline, vm.StatusText);

        api.WorkshopXray = new Error("SND-WORKSHOP-007", ErrorKind.NotFound, "no traces");
        await vm.Refresh(TestContext.Current.CancellationToken);
        Assert.Equal(Labels.WorkshopXrayNoTraces, vm.StatusText);

        await vm.SetHeld(held: true, TestContext.Current.CancellationToken);
        await vm.SetHeld(held: false, TestContext.Current.CancellationToken);
        Assert.True(vm.IsOpen);

        vm.Close();
        Assert.False(vm.IsOpen);
        Assert.False(vm.IsPinned);
        Assert.False(vm.IsHeld);
    }

    [Fact]
    public async Task IsOpen_notifications_track_held_and_pinned_transitions()
    {
        var api = new FakeSindriApi();
        var vm = new WorkshopXrayViewModel(api, static () => null);
        var openStates = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(WorkshopXrayViewModel.IsOpen), StringComparison.Ordinal))
            {
                openStates.Add(vm.IsOpen);
            }
        };

        await vm.SetHeld(held: true, TestContext.Current.CancellationToken);
        await vm.SetHeld(held: false, TestContext.Current.CancellationToken);
        await vm.Toggle(TestContext.Current.CancellationToken);
        await vm.SetHeld(held: true, TestContext.Current.CancellationToken);
        await vm.SetHeld(held: false, TestContext.Current.CancellationToken);
        await vm.Toggle(TestContext.Current.CancellationToken);

        Assert.Equal([true, false, true, true, true, false], openStates);
        Assert.False(vm.IsOpen);
        Assert.False(vm.IsHeld);
        Assert.False(vm.IsPinned);
    }
}
