using System.ComponentModel;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The card's own fields are sent to Sindri (issue 5808).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardDetailsSaveTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7480");
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Closing_the_card_sends_what_was_typed_and_only_that()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);

        card.Notes = "already scoped";
        card.Priority = "High";
        hub.CloseDetail();

        var sent = Assert.Single(_server.DetailSaves);
        Assert.Equal((card.Id, "already scoped", "High", null, null), (sent.Card, sent.Notes, sent.Priority, sent.Due, sent.Labels));
    }

    [Fact]
    public async Task Quitting_with_the_card_open_sends_what_was_typed()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);
        card.DueText = "2026-12-24";

        await OnAHeldThread(hub.SaveOpenCard);

        Assert.Equal("2026-12-24", Assert.Single(_server.DetailSaves).Due);
    }

    [Fact]
    public async Task Notes_say_when_they_are_not_saved_and_when_they_are()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);

        card.Notes = "already scoped";
        Assert.Equal((true, "Not saved yet"), (card.HasUnsavedNotes, card.NotesStateText));

        await hub.SaveDetails(card, Token);
        Assert.Equal((false, "Saved"), (card.HasUnsavedNotes, card.NotesStateText));
    }

    [Fact]
    public async Task Notes_stay_not_saved_when_saving_fails()
    {
        _server.SeedBoards(BoardSamples.Typical);
        _server.DetailsError = new Error("SND-BOARD-001", ErrorKind.Conflict, "busy");
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);

        card.Notes = "already scoped";
        await hub.SaveDetails(card, Token);

        Assert.Equal((true, "Not saved yet"), (card.HasUnsavedNotes, card.NotesStateText));
    }

    [Fact]
    public async Task A_new_title_is_sent_by_itself()
    {
        var (hub, card) = await Opened();

        card.TitleText = "A better title";
        card.Notes = "already scoped";
        await hub.SaveDetails(card, Token);

        Assert.Equal(new (string?, string?)[] { ("A better title", null), (null, "already scoped") }, _server.DetailSaves.Select(static s => (s.Title, s.Notes)));
    }

    [Fact]
    public async Task A_refused_title_goes_back_to_the_one_Sindri_has()
    {
        var (hub, card) = await Opened();
        var was = card.TitleText;
        _server.DetailsError = new Error("SND-CLI-003", ErrorKind.Invalid, "its title comes from Linear");

        card.TitleText = "A better title";
        await hub.SaveDetails(card, Token);

        Assert.Equal(was, card.TitleText);
    }

    [Fact]
    public async Task An_emptied_title_is_not_sent()
    {
        var (hub, card) = await Opened();
        var was = card.TitleText;

        card.TitleText = "  ";
        await hub.SaveDetails(card, Token);

        Assert.Empty(_server.DetailSaves);
        Assert.Equal(was, card.TitleText);
    }

    [Fact]
    public async Task Quitting_with_the_card_open_sends_a_new_title()
    {
        var (hub, card) = await Opened();
        card.TitleText = "A better title";

        await OnAHeldThread(hub.SaveOpenCard);

        Assert.Equal("A better title", Assert.Single(_server.DetailSaves).Title);
    }

    // Enter, then Escape before Sindri answers: the old title must not be sent after the new one
    [Fact]
    public async Task Putting_the_title_back_while_it_is_being_saved_keeps_the_one_being_sent()
    {
        var (hub, card) = await Opened();
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall($"details {card.Id}", answer.Task);
        card.TitleText = "A better title";
        var saving = hub.SaveDetails(card, Token);

        card.RestoreTitle();
        answer.SetResult();
        await saving;
        await hub.SaveDetails(card, Token);

        Assert.Equal("A better title", card.TitleText);
        Assert.Equal("A better title", Assert.Single(_server.DetailSaves).Title);
    }

    [Fact]
    public async Task One_save_goes_at_a_time_and_then_only_the_newest_title()
    {
        var (hub, card, answer, saving) = await Renaming("A better title");

        card.TitleText = "A good title";
        await hub.SaveDetails(card, Token);
        card.TitleText = "The best title";
        await hub.SaveDetails(card, Token);
        Assert.Equal("A better title", Assert.Single(_server.DetailSaves).Title);

        answer.SetResult();
        await saving;

        Assert.Equal(["A better title", "The best title"], _server.DetailSaves.Select(static s => s.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refused_second_title_goes_back_to_the_first_and_not_past_it()
    {
        var (hub, card, answer, saving) = await Renaming("A better title");
        _server.DetailsError = new Error("SND-CLI-003", ErrorKind.Invalid, "no");
        card.TitleText = "The best title";
        await hub.SaveDetails(card, Token);

        answer.SetResult();
        await saving;

        Assert.Equal("A better title", card.TitleText);
        await hub.SaveDetails(card, Token);
        Assert.Equal(["A better title", "The best title"], _server.DetailSaves.Select(static s => s.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_title_sent_last_is_the_one_the_box_goes_back_to()
    {
        var (hub, card, answer, saving) = await Renaming("A better title");
        card.TitleText = "The best title";
        await hub.SaveDetails(card, Token);
        card.RestoreTitle();
        Assert.Equal("The best title", card.TitleText);

        answer.SetResult();
        await saving;
        card.RestoreTitle();

        Assert.Equal("The best title", card.TitleText);
    }

    [Fact]
    public async Task Notes_put_back_while_they_are_being_saved_are_sent_after_the_answer()
    {
        var (hub, card) = await Opened();
        var was = card.Notes;
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall($"details {card.Id}", answer.Task);
        card.Notes = "already scoped";
        var saving = hub.SaveDetails(card, Token);

        card.Notes = was;
        await hub.SaveDetails(card, Token);
        Assert.Single(_server.DetailSaves);
        answer.SetResult();
        await saving;

        Assert.Equal(["already scoped", was], _server.DetailSaves.Select(static s => s.Notes), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Quitting_sends_the_title_that_still_waits_after_the_older_one()
    {
        var (hub, card) = await Opened();
        var answer = RenamingAsTheAppEnds(hub, card);
        card.TitleText = "The best title";
        await hub.SaveDetails(card, Token);

        var quitting = OnAHeldThread(hub.SaveOpenCard);
        Assert.Single(_server.DetailSaves);
        answer.SetResult();
        await quitting;

        Assert.Equal(["A better title", "The best title"], _server.DetailSaves.Select(static s => s.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Quitting_sends_what_waits_on_a_card_that_was_closed()
    {
        var (hub, card) = await Opened();
        var answer = RenamingAsTheAppEnds(hub, card);
        card.TitleText = "The best title";
        hub.CloseDetail();

        var quitting = OnAHeldThread(hub.SaveOpenCard);
        Assert.Single(_server.DetailSaves);
        answer.SetResult();
        await quitting;

        Assert.Equal(["A better title", "The best title"], _server.DetailSaves.Select(static s => s.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_redraw_leaves_a_box_that_waits_alone()
    {
        var (hub, card) = await Opened();
        var was = card.Notes;
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall($"details {card.Id}", answer.Task);
        card.Notes = "already scoped";
        var saving = hub.SaveDetails(card, Token);
        card.Notes = was;
        await hub.SaveDetails(card, Token);

        var board = BoardSamples.Typical;
        _server.SeedBoards(board with { Cards = [.. board.Cards.Select(c => string.Equals(c.Card.Id, card.Id, StringComparison.Ordinal) ? c with { Card = c.Card with { Notes = "already scoped" } } : c)] });
        await hub.Refresh(_url, Token);

        Assert.Equal(was, card.Notes);
        answer.SetResult();
        await saving;
        Assert.Equal(["already scoped", was], _server.DetailSaves.Select(static s => s.Notes), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Quitting_sends_what_waits_anyway_when_the_older_save_stays_unanswered()
    {
        var (hub, card) = await Opened();
        _ = RenamingAsTheAppEnds(hub, card);
        card.TitleText = "The best title";
        await hub.SaveDetails(card, Token);

        var quitting = OnAHeldThread(hub.SaveOpenCard);
        _clock.Advance(TimeSpan.FromMilliseconds(600));
        Assert.Single(_server.DetailSaves);
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        await quitting.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

        Assert.Equal(["A better title", "The best title"], _server.DetailSaves.Select(static s => s.Title), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_redraw_that_fails_does_not_stop_later_saves()
    {
        var (hub, card) = await Opened();
        var failed = false;
        void Fail(object? sender, PropertyChangedEventArgs e)
        {
            if (string.Equals(e.PropertyName, nameof(BoardCardViewModel.Notes), StringComparison.Ordinal))
            {
                failed = true;
                throw new InvalidOperationException("a view failed");
            }
        }

        card.PropertyChanged += Fail;
        var board = BoardSamples.Typical;
        _server.SeedBoards(board with { Cards = [.. board.Cards.Select(c => string.Equals(c.Card.Id, card.Id, StringComparison.Ordinal) ? c with { Card = c.Card with { Notes = "from an agent", Priority = "Urgent" } } : c)] });
        _ = await Record.ExceptionAsync(() => hub.Refresh(_url, Token));
        card.PropertyChanged -= Fail;
        Assert.True(failed);

        card.LabelsText = "typed after";
        await hub.SaveDetails(card, Token);

        // the boxes the redraw did not reach are old, not typed
        var sent = Assert.Single(_server.DetailSaves);
        Assert.Equal(("typed after", null), (sent.Labels, sent.Priority));
    }

    // The shutdown holds the UI thread, so what is posted back to it never runs.
    private TaskCompletionSource RenamingAsTheAppEnds(BoardHubViewModel hub, BoardCardViewModel card)
    {
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall($"details {card.Id}", answer.Task);
        card.TitleText = "A better title";
        _ = OnAHeldThread(() => hub.SaveDetails(card, Token));
        return answer;
    }

    private static Task OnAHeldThread(Func<Task> start)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new HeldThread());
        try
        {
            return start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private sealed class HeldThread : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    // A rename whose answer is held until the test gives it.
    private async Task<(BoardHubViewModel Hub, BoardCardViewModel Card, TaskCompletionSource Answer, Task Saving)> Renaming(string title)
    {
        var (hub, card) = await Opened();
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall($"details {card.Id}", answer.Task);
        card.TitleText = title;
        return (hub, card, answer, hub.SaveDetails(card, Token));
    }

    private async Task<(BoardHubViewModel Hub, BoardCardViewModel Card)> Opened()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);
        return (hub, card);
    }
}
