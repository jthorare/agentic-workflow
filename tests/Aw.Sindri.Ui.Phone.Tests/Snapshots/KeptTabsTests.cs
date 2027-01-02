using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Snapshots;

/// <summary>The whole app over what an earlier run kept: what it draws before the computer answers, what it refuses until then, and when it forgets.</summary>
[Trait("Lane", "integration")]
public sealed class KeptTabsTests : IDisposable
{
    private const string List = "GET /sindri/boards";
    private const string Board = "GET /sindri/boards/brd_1";
    private const string Move = "POST /sindri/board-cards/move";
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress","Done"],"autoMove":false}""";

    private readonly TempFolder _temp = new();
    private readonly FakeProtectedFiles _files;
    private readonly PhoneRig _rig = new(
        new SavedComputer(PhoneRig.Work, HasKey: true, KnownInstants.Epoch.AddDays(-2)),
        new SavedComputer(PhoneRig.Studio, HasKey: true, KnownInstants.Epoch.AddDays(-1)));

    public KeptTabsTests()
    {
        _files = new FakeProtectedFiles(_temp.Path);
        _rig.Store.Snapshots = _files;
        _rig.Sindri.On(List, $$"""{"boards":[{{Row}}]}""");
        _rig.Sindri.On(Board, $$$"""
            {"boards":null,"board":{"board":{{{Row}}},
            "cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fresh card","version":2}}],"prOnly":[],"leftBehind":0}}
            """);
    }

    public void Dispose()
    {
        // why: the app writes off this thread, and a write that is still to come would make the folder again. A wipe waits for one and drops the rest
        _rig.Book.Snapshots.WipeAll();
        _temp.Dispose();
    }

    // The clock stands still and no call is made, so what shows came from the phone alone.
    [Fact]
    public void The_app_opens_on_the_last_board_before_the_computer_answers() => Run(async () =>
    {
        _rig.Gate.PauseAt(FakeStep.Open);   // the computer never answers
        await Unlock();

        var home = _rig.On<HomeViewModel>();
        Assert.Equal(PhoneRig.Studio, home.Computer);
        Assert.Equal("Kept card", Assert.Single(Tab<BoardsViewModel>(home).Cards).Title);
        Assert.NotNull(Tab<BoardsViewModel>(home).Kept);
        Assert.Equal("1", Tab<NeedsYouViewModel>(home).Badge);
        Assert.Contains(Tab<UsageViewModel>(home).Providers, static p => p.Unknown is null);
        Assert.Empty(_rig.Sindri.Calls);
    });

    [Fact]
    public void A_locked_app_reads_and_shows_nothing_of_it() => Run(async () =>
    {
        _rig.Lock.Passes = false;
        await Unlock();

        _ = _rig.On<LockViewModel>();
        Assert.Equal(3, _files.Files.Length);
    });

    [Fact]
    public void Nothing_can_be_moved_from_a_kept_board_until_it_was_read_again() => Run(async () =>
    {
        _rig.Sindri.On(Move, """{"card":"card_1","sequence":3}""");
        var held = _rig.Sindri.Hold(Board);
        await Unlock();
        var boards = Tab<BoardsViewModel>(_rig.On<HomeViewModel>());
        await _rig.Until(() => _rig.Sindri.Calls.Contains(Board, StringComparer.Ordinal));
        var card = Assert.Single(boards.Cards);

        await Assert.Single(card.Moves).Open.Run();

        Assert.False(card.IsConfirmed);
        Assert.DoesNotContain(Move, _rig.Sindri.Calls, StringComparer.Ordinal);

        held.SetResult();
        await _rig.Until(() => boards.Kept is null);
        Assert.Equal("Fresh card", card.Title);
        Assert.True(card.IsConfirmed);

        await Assert.Single(card.Moves).Open.Run();
        Assert.Contains(Move, _rig.Sindri.Calls, StringComparer.Ordinal);
    });

    // Edit, link, proof, merge, remove, add, settings: each is a sheet, and no sheet opens.
    [Fact]
    public void No_sheet_opens_and_nothing_is_taken_out_of_automation_on_a_kept_board() => Run(async () =>
    {
        var held = _rig.Sindri.Hold(Board);
        await Unlock();
        var boards = Tab<BoardsViewModel>(_rig.On<HomeViewModel>());
        await _rig.Until(() => _rig.Sindri.Calls.Contains(Board, StringComparer.Ordinal));
        var card = Assert.Single(boards.Cards);

        foreach (var tap in (PhoneCommand[])[card.Edit, card.AddLink, card.Proof, card.Merge, card.Remove, card.HandsOff, boards.AddCard, boards.Settings, boards.Past, boards.More, boards.NewBoard])
        {
            await tap.Run();
            Assert.Null(boards.Sheet);
        }

        Assert.False(boards.CanChange);
        Assert.DoesNotContain(_rig.Sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal));

        held.SetResult();
        await _rig.Until(() => boards.CanChange);
        await card.Edit.Run();
        Assert.NotNull(boards.Sheet);
    });

    [Fact]
    public void A_kept_reply_box_sends_nothing() => Run(async () =>
    {
        _rig.Gate.PauseAt(FakeStep.Open);   // the computer never answers
        await Unlock();
        var talk = Assert.Single(Tab<BoardsViewModel>(_rig.On<HomeViewModel>()).Cards).Talk;
        Assert.NotNull(talk);
        talk.Draft = "Go on";

        await talk.Send.Run();

        Assert.False(talk.CanSend);
        Assert.Empty(_rig.Sindri.Sent);
    });

    [Fact]
    public void A_kept_question_has_no_answer_to_tap_until_it_was_read_again() => Run(async () =>
    {
        Waits.Decisions(_rig.Sindri, risky: false, "DEC-1");
        var held = _rig.Sindri.Hold(Waits.Rows);
        await Unlock();
        var needs = Tab<NeedsYouViewModel>(_rig.On<HomeViewModel>());
        var kept = Assert.Single(needs.Cards);

        Assert.True(kept is { IsKept: true, Choices.Count: 0, TakesReply: false, OnComputerOnly: false });

        await _rig.Until(() => _rig.Sindri.Calls.Contains(Waits.Rows, StringComparer.Ordinal));
        held.SetResult();
        await _rig.Until(() => needs.Kept is null);
        Assert.Equal(2, Assert.Single(needs.Cards).Choices.Count);
    });

    [Fact]
    public void A_read_that_fails_keeps_the_board_and_its_buttons_off() => Run(async () =>
    {
        _rig.Sindri.Drop(Board);
        await Unlock();
        var boards = Tab<BoardsViewModel>(_rig.On<HomeViewModel>());

        await _rig.Until(() => boards.Problem is not null);

        Assert.NotNull(boards.Kept);
        Assert.False(Assert.Single(boards.Cards).IsConfirmed);
    });

    [Fact]
    public void What_was_read_is_there_for_the_next_start() => Run(async () =>
    {
        await Unlock();
        var boards = Tab<BoardsViewModel>(_rig.On<HomeViewModel>());
        await _rig.Until(() => boards.Kept is null);

        await _rig.App.Leave();

        Assert.Equal("Fresh card", new SnapshotCache(_files).Read<BoardsSnapshot>("studio")?.Board.Cards?[0].Card.Title);
    });

    [Fact]
    public void The_lock_deletes_everything_before_it_closes_a_link() => Run(async () =>
    {
        await Unlock();
        await _rig.Until(() => _rig.On<HomeViewModel>().IsLive);
        await _rig.App.Leave();
        Assert.NotEmpty(_files.Files);
        _rig.Clock.Advance(TimeSpan.FromMinutes(5));

        var back = _rig.App.Return();

        Assert.Empty(_files.Files);
        await back;
        Assert.Empty(_files.Files);
    });

    [Fact]
    public void A_short_look_away_deletes_nothing() => Run(async () =>
    {
        await Unlock();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(4));

        await _rig.App.Return();

        Assert.NotEmpty(_files.Files);
    });

    // iOS says "back on the screen" at a first start too.
    [Fact]
    public void A_start_that_is_locked_deletes_nothing() => Run(async () =>
    {
        await _rig.App.Return();

        _ = _rig.On<LockViewModel>();
        Assert.Equal(3, _files.Files.Length);
    });

    [Fact]
    public void A_removed_computer_leaves_nothing() => Run(async () =>
    {
        await Unlock();
        var home = _rig.On<HomeViewModel>();
        await _rig.Until(() => home.IsLive);
        await home.OpenComputers.Run();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap(1);
        await _rig.On<ComputerFormViewModel>().Remove.Run();

        await _rig.On<RemoveComputerViewModel>().Remove.Run();
        await _rig.App.Leave();

        Assert.Empty(_files.Files);
    });

    [Fact]
    public void A_phone_that_the_computer_removed_keeps_nothing_of_it() => Run(async () =>
    {
        await Unlock();
        await _rig.Until(() => _rig.On<HomeViewModel>().IsLive);
        _rig.Http.RevokeAll();
        _rig.App.Session.CheckNow(PhoneRig.Studio.Id);

        _ = await _rig.Until<FailureViewModel>(clock: true);

        Assert.Empty(_files.Files);
    });

    [Fact]
    public void A_new_pairing_starts_without_what_the_old_one_read() => Run(async () =>
    {
        await _rig.Secrets.Save(PhoneRig.Studio.Id, new StoredLink(new HostKeyPin(_rig.Machine.HostKey.Type, _rig.Machine.HostKey.Sha256)), CancellationToken.None);
        _ = _rig.Sindri.Hold(List);
        _ = _rig.Sindri.Hold(Waits.Rows);
        await Unlock();

        await _rig.Until(() => _rig.App.Screen is HomeViewModel { IsLive: true });

        Assert.Empty(_files.Files);
    });

    [Theory]
    [InlineData("other.local", "joi")]
    [InlineData("studio-mac.local", "somebody")]
    public async Task A_computer_with_another_address_starts_without_them(string host, string user)
    {
        await KeepAll();
        var book = new PhoneBook(_rig.Store);

        book.Put(PhoneRig.Studio with { Host = host, User = user });

        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task A_computer_that_only_got_another_name_keeps_them()
    {
        await KeepAll();
        var book = new PhoneBook(_rig.Store);

        book.Put(PhoneRig.Studio with { Name = "the studio" });

        Assert.Equal(3, _files.Files.Length);
    }

    [Fact]
    public void Without_a_kept_board_the_app_opens_on_the_list() => _rig.Run(() =>
    {
        _ = _rig.On<ComputersViewModel>();
        return Task.CompletedTask;
    });

    private static T Tab<T>(HomeViewModel home) => home.Pages.Select(static p => p.Model).OfType<T>().Single();

    private Task Unlock() => _rig.On<LockViewModel>().Unlock.Run();

    private void Run(Func<Task> flow) => UiPump.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await KeepAll();
        await flow();
    });

    private async Task KeepAll()
    {
        var cache = new SnapshotCache(_files);
        var at = KnownInstants.Epoch.AddHours(-1);
        var board = new BoardRowView("brd_1", "Sprint", ["In Progress", "Done"]);
        await cache.Keep("studio", BoardsSnapshot.Of(at, [board], new ComposedBoardView(board, [new BoardCardView(new BoardCardRowView("card_1", "In Progress", "Kept card", Version: 1))], [], LeftBehind: 0)), cache.Turn);
        await cache.Keep("studio", new NeedsYouSnapshot(at, [new KeptRow("decision:DEC-1", "Title of DEC-1", "asked by a session", "Push?")]), cache.Turn);
        await cache.Keep("studio", new UsageSnapshot(at, new UsageLimitsView([new UsageProviderView("codex", "ok", at, [new UsageWindowView("weekly", 42, ResetsAt: null)])])), cache.Turn);
    }
}
