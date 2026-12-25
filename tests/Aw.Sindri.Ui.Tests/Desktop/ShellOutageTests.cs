using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Around an outage (#3688): a click always answers, and a page on screen or failed is read again once Sindri is back.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellOutageTests : IDisposable
{
    private readonly InlineUiContext _ui = new();
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly ShellViewModel _shell;

    public ShellOutageTests() => _shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());

    public void Dispose() => _ui.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Check_and_save_for_Linear_answers_while_Sindri_is_down()
    {
        await Up();
        await Down();

        _shell.LinearConnection.WriteKey = "lin_api_sample";
        await _shell.LinearConnection.CheckWrite(Token);

        Assert.True(_shell.LinearConnection.HasError);
    }

    [Fact]
    public async Task Check_and_save_for_Linear_answers_when_Sindri_was_never_there()
    {
        await _shell.Restore(Token);
        _ = _shell.Run(Token);
        await Eventually(() => _shell.State == ShellState.NotRunning);

        _shell.LinearConnection.WriteKey = "lin_api_sample";
        await _shell.LinearConnection.CheckWrite(Token);

        Assert.Contains("not running", _shell.LinearConnection.ErrorText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Check_note_answers_while_Sindri_is_down()
    {
        await Up();
        await Down();

        _shell.TodoNoteCard.SelectedVault = "notes";
        _shell.TodoNoteCard.NoteText = "todo.md";
        await _shell.TodoNoteCard.Check(Token);

        Assert.NotEmpty(_shell.TodoNoteCard.ErrorText);
    }

    [Fact]
    public async Task An_answer_Sindri_refuses_after_an_outage_is_not_Not_running()
    {
        await Up();
        await Down();

        _server.Refusal = ("SND-AUTH-001", "sample refusal");
        _server.ComeUp();
        _records.Write(A.Record());
        await Advancing(() => _shell.State == ShellState.Unreadable);

        Assert.False(_shell.Health.IsNotRunning);
    }

    [Fact]
    public async Task A_pull_request_link_opened_during_an_outage_is_read_once_Sindri_is_back()
    {
        await Up();
        await Down();

        Assert.True(DeepLink.TryParse("reviews/acme/api/2071", out var link));
        _shell.Navigate(link);
        var asked = _server.ReviewPageReads.Count;
        _server.ComeUp();
        _records.Write(A.Record());

        await Advancing(() => _shell.State == ShellState.Normal && _server.ReviewPageReads.Count > asked);
        Assert.Equal(("acme/api", 2071), _server.ReviewPageReads[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Workflows_around_an_outage_is_read_once_Sindri_is_back(bool beforeTheAppNoticed)
    {
        await Up();
        _shell.GoTo(PageId.Workflows);
        await Eventually(() => !_shell.Workflows.IsReading);
        _shell.GoTo(PageId.Home);

        if (beforeTheAppNoticed)
        {
            _server.GoDown();
            _shell.GoTo(PageId.Workflows);
        }

        await Down();
        if (!beforeTheAppNoticed)
        {
            _shell.GoTo(PageId.Workflows);
        }

        var asked = _server.WorkflowsCalls;
        _server.ComeUp();
        _records.Write(A.Record());

        await Advancing(() => _shell.State == ShellState.Normal && _server.WorkflowsCalls > asked && !_shell.Workflows.IsFailed);
    }

    [Fact]
    public async Task A_Context_read_that_fails_after_the_outage_was_noticed_is_read_again()
    {
        await Up();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.WholeMapGate = held;
        _shell.GoTo(PageId.Context);
        await Eventually(() => _shell.Context.Whole.IsLoading);

        await Down();
        _server.WholeMapGate = null;
        held.SetResult();
        await Eventually(() => _shell.Context.Whole.IsFailed);
        _server.ComeUp();
        _records.Write(A.Record());

        await Advancing(() => _shell.State == ShellState.Normal && _shell.Context.Whole.IsReady);
    }

    private async Task Up()
    {
        _records.Write(A.Record());
        _server.Current = A.Status();
        await _shell.Restore(Token);
        _ = _shell.Run(Token);
        await Eventually(() => _shell.State == ShellState.Normal);
    }

    private async Task Down()
    {
        _server.GoDown();
        _records.Remove();
        await Advancing(() => _shell.State == ShellState.NotRunning);
    }

    private async Task Advancing(Func<bool> condition) => await Eventually(() =>
    {
        if (!condition())
        {
            _clock.Advance(HealthViewModel.RetryEvery);
        }

        return condition();
    });

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)   // 2 s: the follower runs on the thread pool
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }
}
