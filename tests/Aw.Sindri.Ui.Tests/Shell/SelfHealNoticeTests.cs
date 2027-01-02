using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Toast;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>
/// The System page's self-heal line and its toast (#5152). The line says what the status says: how many drafts, the newest one's time, the folder;
/// nothing while there is no draft. The toast shows once per draft written while the app is open: never for a draft that was there when it opened,
/// never twice for the same draft.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SelfHealNoticeTests
{
    private const string Folder = "/state/self-heal/drafts";

    // The app opens at A.Noon (the harness clock): one draft from before that, one from after.
    private static readonly DateTimeOffset _before = A.Noon.AddHours(-1);
    private static readonly DateTimeOffset _after = A.Noon.AddMinutes(3);

    private static readonly Uri _api = A.Record().Url;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StatusView With(int count, DateTimeOffset? newestAt) => A.Status() with { SelfHeal = new SelfHealView(count, newestAt, Folder) };

    private static StatusView Unreadable() => A.Status() with { SelfHeal = new SelfHealView(0, NewestAt: null, Folder, Unreadable: true) };

    // How many times the view model said a draft was written.
    private static Func<int> Signals(HealthViewModel vm)
    {
        var count = 0;
        vm.SelfHealDraftWritten += (_, _) => count++;
        return () => count;
    }

    [Fact]
    public async Task No_draft_shows_no_line()
    {
        var system = new SystemTestHarness();

        await system.Show(A.Status());

        Assert.Equal((string.Empty, false), (system.Vm.SelfHealLine, system.Vm.ShowSelfHealLine));
    }

    [Fact]
    public async Task One_draft_shows_the_count_the_newest_time_and_the_folder()
    {
        var system = new SystemTestHarness();

        await system.Show(With(1, _before));

        Assert.Equal(Labels.SelfHealDrafts(1, _before, Folder), system.Vm.SelfHealLine);
        Assert.StartsWith("Self-heal couldn't fix 1 problem and wrote a draft · newest ", system.Vm.SelfHealLine, StringComparison.Ordinal);
        Assert.EndsWith(" · " + Folder, system.Vm.SelfHealLine, StringComparison.Ordinal);
        Assert.True(system.Vm.ShowSelfHealLine);
    }

    [Fact]
    public async Task Several_drafts_show_their_number()
    {
        var system = new SystemTestHarness();

        await system.Show(With(3, _before));

        Assert.StartsWith("Self-heal couldn't fix 3 problems and wrote a draft of each · newest ", system.Vm.SelfHealLine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_line_goes_when_the_drafts_are_gone()
    {
        var system = new SystemTestHarness();
        await system.Show(With(2, _before));

        system.Vm.Show(_api, A.Status());

        Assert.False(system.Vm.ShowSelfHealLine);
    }

    [Fact]
    public async Task A_folder_sindri_cannot_read_says_so_and_is_no_news()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);

        await system.Show(Unreadable());
        system.Vm.Show(_api, Unreadable());

        Assert.Equal(Labels.SelfHealUnreadable(Folder), system.Vm.SelfHealLine);
        Assert.True(system.Vm.ShowSelfHealLine);
        Assert.Equal(0, signals());
    }

    [Fact]
    public async Task The_line_hides_with_the_cards_when_sindri_is_not_running()
    {
        var system = new SystemTestHarness();
        await system.Show(With(1, _before));

        _ = system.Vm.NotRunning(Labels.NoLease);

        Assert.False(system.Vm.ShowSelfHealLine);
    }

    [Fact]
    public async Task Drafts_that_were_there_when_the_app_opened_raise_no_toast()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);

        await system.Show(With(2, _before));

        Assert.True(system.Vm.ShowSelfHealLine);
        Assert.Equal(0, signals());
    }

    [Fact]
    public async Task A_draft_written_while_the_app_is_open_raises_one_toast_however_often_it_is_read()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);
        await system.Show(A.Status());

        system.Vm.Show(_api, With(1, _after));
        system.Vm.Show(_api, With(1, _after));
        system.Vm.Show(_api, With(1, _after));

        Assert.Equal(1, signals());
    }

    [Fact]
    public async Task A_draft_written_while_sindri_was_down_raises_the_toast_on_the_first_status()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);
        _ = system.Vm.NotRunning(Labels.NothingAnswered);

        await system.Show(With(1, _after));

        Assert.Equal(1, signals());
    }

    [Fact]
    public async Task A_newer_draft_beside_older_ones_raises_one_more_toast()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);
        await system.Show(With(2, _before));

        system.Vm.Show(_api, With(3, _after));
        system.Vm.Show(_api, With(3, _after));

        Assert.Equal(1, signals());
    }

    [Fact]
    public async Task Deleting_the_newest_draft_makes_no_older_one_news()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);
        await system.Show(With(2, _before));

        system.Vm.Show(_api, With(1, _before.AddHours(-1)));
        system.Vm.Show(_api, A.Status());
        system.Vm.Show(_api, With(1, _before.AddHours(-1)));

        Assert.Equal(0, signals());
    }

    [Fact]
    public async Task A_folder_that_becomes_readable_shows_its_old_drafts_without_a_toast()
    {
        var system = new SystemTestHarness();
        var signals = Signals(system.Vm);
        await system.Show(Unreadable());

        system.Vm.Show(_api, With(2, _before));

        Assert.Equal(0, signals());
        Assert.StartsWith("Self-heal couldn't fix 2 problems", system.Vm.SelfHealLine, StringComparison.Ordinal);
    }

    [Fact]
    public Task The_shell_shows_the_toast_once_for_a_new_draft() => UiThread.Run(async () =>
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        shell.Health.Show(_api, A.Status());
        Assert.False(shell.Toast.IsShown);

        shell.Health.Show(_api, With(1, _after));

        Assert.True(shell.Toast.IsShown);
        Assert.Equal(Labels.SelfHealToast, shell.Toast.Text);
        Assert.False(shell.Toast.HasUndo);
    }, Token);

    [Fact]
    public Task The_shells_draft_toast_leaves_an_Undo_on_screen() => UiThread.Run(async () =>
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        shell.ShowToast(new ToastMessage("Done.", static () => Task.FromResult<string?>(null)));

        shell.Health.Show(_api, With(1, _after));

        Assert.Equal(("Done.", true), (shell.Toast.Text, shell.Toast.CanUndo));
        Assert.True(await shell.Toast.Undo());
        Assert.Equal(Labels.SelfHealToast, shell.Toast.Text);
    }, Token);

    [Fact]
    public Task The_shell_shows_no_toast_for_a_draft_from_before_it_opened() => UiThread.Run(async () =>
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);

        shell.Health.Show(_api, With(1, _before));
        shell.Health.Show(_api, With(1, _before));

        Assert.False(shell.Toast.IsShown);
    }, Token);
}
