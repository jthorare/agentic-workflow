using System.Globalization;
using System.Text;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Widgets;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Widgets;

/// <summary>What the widgets' file holds after a read, a failed read, a removal and a restart.</summary>
[Trait("Lane", "unit")]
public sealed class WidgetSnapshotBuilderTests : IDisposable
{
    private static readonly CancellationToken _ct = CancellationToken.None;

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemoryWidgetSnapshotStorage _file = new();
    private readonly PhoneBook _book = new(new InMemoryPhoneStore
    {
        Data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true)] },
    });

    private readonly Dictionary<ComputerId, Func<Task<WidgetRead>>> _answers = [];
    private readonly List<ComputerId> _asked = [];
    private int _reloads;
    private WidgetSnapshotBuilder? _builder;

    private WidgetSnapshotBuilder Builder => _builder ??= Make();

    public void Dispose() => _builder?.Dispose();

    [Fact]
    public async Task Titles_stay_readable_and_a_secret_in_one_does_not()
    {
        var secret = "ghp_" + new string('a', 36);
        Says(PhoneRig.Studio, Waiting("Fix login with " + secret));
        Says(PhoneRig.Work, Waiting("Ship the release", "Name the board"));

        Assert.True(await Builder.Refresh(only: null, _ct));

        var shown = await Shown();
        Assert.StartsWith("Fix login with ", shown.Computers[0].NeedsYou[0].Title, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, Encoding.UTF8.GetString(_file.SnapshotBytes()!.Value.Span), StringComparison.Ordinal);
        Assert.Equal(3, shown.AllComputers.NeedsYouCount);
        Assert.Equal(["studio", "work", "work"], shown.AllComputers.NeedsYou.Select(static i => i.ComputerId), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_read_of_one_computer_leaves_the_others_as_old_as_they_are()
    {
        Says(PhoneRig.Studio, Waiting("One"));
        Says(PhoneRig.Work, Waiting("Two"));
        _ = await Builder.Refresh(only: null, _ct);
        _clock.Advance(TimeSpan.FromMinutes(20));
        Says(PhoneRig.Studio, Waiting());

        _ = await Builder.Refresh(PhoneRig.Studio.Id, _ct);

        var shown = await Shown();
        Assert.Equal((0, KnownInstants.Epoch.AddMinutes(20)), (shown.Computers[0].NeedsYouCount, shown.Computers[0].AsOf));
        Assert.Equal((1, KnownInstants.Epoch), (shown.Computers[1].NeedsYouCount, shown.Computers[1].AsOf));
        Assert.Equal(KnownInstants.Epoch, shown.AllComputers.AsOf);
    }

    [Fact]
    public async Task A_computer_that_cannot_be_reached_keeps_its_old_rows_and_says_it_is_offline()
    {
        Says(PhoneRig.Studio, Waiting("One"));
        _ = await Builder.Refresh(PhoneRig.Studio.Id, _ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Says(PhoneRig.Studio, new WidgetRead(WidgetReadState.Offline));

        Assert.False(await Builder.Refresh(PhoneRig.Studio.Id, _ct));

        var studio = (await Shown()).Computers.Single();
        Assert.False(studio.IsOnline);
        Assert.Equal("One", studio.NeedsYou.Single().Title);
        Assert.Equal(KnownInstants.Epoch, studio.AsOf);
    }

    [Fact]
    public async Task A_list_that_was_not_answered_keeps_its_old_rows()
    {
        Says(PhoneRig.Studio, Waiting("One") with { Reviews = new WidgetSection(1, [new WidgetItemSummary("demo/app#7", "Fix cache race")]) });
        _ = await Builder.Refresh(PhoneRig.Studio.Id, _ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        Says(PhoneRig.Studio, Waiting("Two"));

        _ = await Builder.Refresh(PhoneRig.Studio.Id, _ct);

        var studio = (await Shown()).Computers.Single();
        Assert.Equal(("Two", 1, "Fix cache race"), (studio.NeedsYou.Single().Title, studio.ReviewsWaitingCount, studio.Reviews.Single().Title));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_computer_that_is_removed_or_forgets_this_phone_leaves_the_file(bool removed)
    {
        Says(PhoneRig.Studio, Waiting("One"));
        Says(PhoneRig.Work, Waiting("Two"));
        _ = await Builder.Refresh(only: null, _ct);

        if (removed)
        {
            _book.Remove(PhoneRig.Studio.Id);
        }
        else
        {
            _book.NoteAccessEnded(PhoneRig.Studio.Id);
        }

        await Builder.Last;
        Assert.Equal("work", Assert.Single((await Shown()).Computers).ComputerId);
        _book.Remove(PhoneRig.Work.Id);
        await Builder.Last;
        Assert.Null(_file.SnapshotBytes());
    }

    [Fact]
    public async Task A_read_that_was_under_way_does_not_bring_a_removed_computer_back()
    {
        var answer = new TaskCompletionSource<WidgetRead>(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers[PhoneRig.Studio.Id] = () => answer.Task;
        var reading = Builder.Refresh(PhoneRig.Studio.Id, _ct);

        _book.NoteAccessEnded(PhoneRig.Studio.Id);
        answer.SetResult(Waiting("One"));

        _ = await reading;
        await Builder.Last;
        Assert.Null(_file.SnapshotBytes());
    }

    [Fact]
    public async Task A_slow_read_does_not_go_over_a_newer_one()
    {
        var slow = new TaskCompletionSource<WidgetRead>(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers[PhoneRig.Studio.Id] = () => slow.Task;
        var first = Builder.Refresh(PhoneRig.Studio.Id, _ct);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Says(PhoneRig.Studio, Waiting("Newer"));
        _ = await Builder.Refresh(PhoneRig.Studio.Id, _ct);

        slow.SetResult(Waiting("Older"));
        _ = await first;

        Assert.Equal("Newer", (await Shown()).Computers.Single().NeedsYou.Single().Title);
    }

    [Fact]
    public async Task Two_computers_read_at_the_same_instant_are_both_written()
    {
        // The store takes only a newer time, and a phone's clock can stand still or be set back.
        Says(PhoneRig.Studio, Waiting("One"));
        Says(PhoneRig.Work, Waiting("Two"));
        _ = await Builder.Refresh(PhoneRig.Studio.Id, _ct);

        Assert.True(await Builder.Refresh(PhoneRig.Work.Id, _ct));

        Assert.Equal(2, (await Shown()).Computers.Count);
    }

    [Fact]
    public async Task A_start_takes_out_what_a_killed_app_left_behind()
    {
        Says(PhoneRig.Studio, Waiting("One"));
        Says(PhoneRig.Work, Waiting("Two"));
        using (var before = Make())
        {
            _ = await before.Refresh(only: null, _ct);
        }

        _book.Remove(PhoneRig.Studio.Id);   // nobody listened: the app was killed before the wipe

        await Builder.Last;
        Assert.Equal("work", Assert.Single((await Shown()).Computers).ComputerId);
    }

    [Fact]
    public async Task A_link_that_comes_back_at_once_is_read_once()
    {
        Says(PhoneRig.Studio, Waiting("One"));
        await Builder.Last;

        _book.NoteConnected(PhoneRig.Studio.Id, KnownInstants.Epoch);
        await Builder.Last;
        _book.NoteConnected(PhoneRig.Studio.Id, KnownInstants.Epoch);
        await Builder.Last;
        Assert.Equal([PhoneRig.Studio.Id], _asked);

        _clock.Advance(WidgetSnapshotBuilder.Pause);
        _book.NoteConnected(PhoneRig.Studio.Id, KnownInstants.Epoch);
        await Builder.Last;
        Assert.Equal((2, 2), (_asked.Count, _reloads));
    }

    private static WidgetRead Waiting(params string[] titles) =>
        new(WidgetReadState.Answered, new WidgetSection(titles.Length, [.. titles.Select(static (t, i) => new WidgetItemSummary($"id-{i.ToString(CultureInfo.InvariantCulture)}", t))]));

    private void Says(Computer computer, WidgetRead read) => _answers[computer.Id] = () => Task.FromResult(read);

    private WidgetSnapshotBuilder Make() => new(
        new WidgetPorts(_file, () => _ = Interlocked.Increment(ref _reloads)),
        _book,
        (id, _) =>
        {
            _asked.Add(id);
            return _answers.TryGetValue(id, out var answer) ? answer() : Task.FromResult(new WidgetRead(WidgetReadState.NotAsked));
        },
        _clock);

    private async Task<WidgetSnapshot> Shown()
    {
        using var store = new WidgetSnapshotStore(_file);
        return Assert.IsType<WidgetSnapshot>((await store.ReadAsync(_ct)).Value);
    }
}
