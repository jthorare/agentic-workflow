using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>Issue 6397: Ctrl+Enter starts the run from either field of the Run now form, through the real shell window.</summary>
[Lane(TestLane.Integration)]
public sealed class RunNowKeyTests : IDisposable
{
    private readonly List<Window> _windows = [];
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly InMemoryEndpointRecords _records = new();
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _stop.Dispose();

    [Theory]
    [InlineData("RunInputJson")]
    [InlineData("RunInputCard")]
    public Task Ctrl_Enter_in_a_field_starts_the_run(string field) => OnUi(async () =>
    {
        var (window, shell) = await WithForm();
        var form = shell.Workflows.RunInput!;
        form.SelectedCard = form.Cards[0];
        var typed = form.Json;
        Assert.True(Named<Control>(window, field).Focus(NavigationMethod.Tab));

        PressEnter(window, RawInputModifiers.Control);
        await Until(() => !shell.Workflows.HasRunInput);

        _ = Assert.Single(_f.Server.StartedWorkflows);
        Assert.Equal(typed, form.Json);
    });

    [Theory]
    [InlineData("RunInputJson")]
    [InlineData("RunInputCard")]
    public Task Ctrl_Enter_starts_nothing_while_Start_run_is_disabled(string field) => OnUi(async () =>
    {
        var (window, shell) = await WithForm();   // no card picked yet
        Assert.False(Named<Button>(window, "RunInputStart").IsEnabled);
        Assert.True(Named<Control>(window, field).Focus(NavigationMethod.Tab));

        PressEnter(window, RawInputModifiers.Control);

        Assert.True(shell.Workflows.HasRunInput);
        Assert.Empty(_f.Server.StartedWorkflows);
    });

    [Fact]
    public Task Enter_alone_in_the_JSON_field_starts_nothing() => OnUi(async () =>
    {
        var (window, shell) = await WithForm();
        var form = shell.Workflows.RunInput!;
        form.SelectedCard = form.Cards[0];
        var typed = form.Json;
        Assert.True(Named<TextBox>(window, "RunInputJson").Focus(NavigationMethod.Tab));

        PressEnter(window, RawInputModifiers.None);

        Assert.NotEqual(typed, form.Json, StringComparer.Ordinal);
        Assert.Empty(_f.Server.StartedWorkflows);
    });

    private static void PressEnter(Window window, RawInputModifiers modifiers)
    {
        window.KeyPress(Key.Enter, modifiers, PhysicalKey.Enter, keySymbol: null);
        Settle(window);
    }

    private async Task OnUi(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(RunNowKeyTests).Assembly)
            .Dispatch(async () =>
            {
                try
                {
                    await body();
                }
                finally
                {
                    await _stop.CancelAsync();
                    _windows.ForEach(w => w.Close());
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            }, Token);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(condition());
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);

    // the Run now form open for a workflow that reads a card and one more name
    private async Task<(ShellWindow Window, ShellViewModel Shell)> WithForm()
    {
        var shown = Golden("workflows-slug", "found");
        shown["payloadReads"] = new JsonObject { ["names"] = new JsonArray("cardId", "title"), ["whole"] = false };
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, shown.ToJsonString());
        _f.Server.SeedBoards(new ComposedBoardView(new BoardRowView("brd-1", "Work", ["Todo"]),
            [new BoardCardView(new BoardCardRowView("crd_1", "Todo", "Ship it", "GH-34"))], PrOnly: [], LeftBehind: 0));
        _records.Write(A.Record());
        _f.Server.Catalog = RouteAnswer.Api("commands", "catalog");
        _f.Server.NeedsYouView = RouteAnswer.Api("needs-you", "empty");
        var shell = new ShellViewModel(_records, _f.Server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        var window = new ShellWindow { DataContext = shell, Width = 1400, Height = 900 };
        _windows.Add(window);
        window.Show();
        _ = shell.Run(_stop.Token);
        await Until(() => shell.State == ShellState.Normal);
        shell.GoTo(PageId.Workflows);
        await Until(() => shell.Workflows.Rows.Count == 2);
        await shell.Workflows.OpenWorkflow(Slug, Token);
        await shell.Workflows.RunNow(Token);
        Settle(window);
        await Until(() => shell.Workflows.RunInput is { Cards.Count: > 0 });
        Settle(window);
        return (window, shell);
    }
}
