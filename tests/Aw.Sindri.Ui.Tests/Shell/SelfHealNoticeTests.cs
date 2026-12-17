using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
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

    private static readonly DateTimeOffset _first = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static readonly Uri _api = A.Record().Url;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StatusView With(int count, DateTimeOffset? newestAt) => A.Status() with { SelfHeal = new SelfHealView(count, newestAt, Folder) };

    private static StatusView Unreadable() => A.Status() with { SelfHeal = new SelfHealView(0, NewestAt: null, Folder, Unreadable: true) };

    private static List<string> Toasts(HealthViewModel vm)
    {
        List<string> folders = [];
        vm.SelfHealDraftWritten += (_, written) => folders.Add(written.Folder);
        return folders;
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

        await system.Show(With(1, _first));

        Assert.Equal(Labels.SelfHealDrafts(1, _first, Folder), system.Vm.SelfHealLine);
        Assert.StartsWith("Self-heal left 1 draft · newest ", system.Vm.SelfHealLine, StringComparison.Ordinal);
        Assert.EndsWith(" · " + Folder, system.Vm.SelfHealLine, StringComparison.Ordinal);
        Assert.True(system.Vm.ShowSelfHealLine);
    }

    [Fact]
    public async Task Several_drafts_show_their_number()
    {
        var system = new SystemTestHarness();

        await system.Show(With(3, _first));

        Assert.StartsWith("Self-heal left 3 drafts · newest ", system.Vm.SelfHealLine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_line_goes_when_the_drafts_are_gone()
    {
        var system = new SystemTestHarness();
        await system.Show(With(2, _first));

        system.Vm.Show(_api, A.Status());

        Assert.False(system.Vm.ShowSelfHealLine);
    }

    [Fact]
    public async Task A_folder_sindri_cannot_read_says_so_and_is_no_news()
    {
        var system = new SystemTestHarness();
        var toasts = Toasts(system.Vm);

        await system.Show(Unreadable());
        system.Vm.Show(_api, Unreadable());

        Assert.Equal(Labels.SelfHealUnreadable(Folder), system.Vm.SelfHealLine);
        Assert.True(system.Vm.ShowSelfHealLine);
        Assert.Empty(toasts);
    }

    [Fact]
    public async Task The_line_hides_with_the_cards_when_sindri_is_not_running()
    {
        var system = new SystemTestHarness();
        await system.Show(With(1, _first));

        _ = system.Vm.NotRunning(Labels.NoLease);

        Assert.False(system.Vm.ShowSelfHealLine);
    }

    [Fact]
    public async Task Drafts_that_were_there_when_the_app_opened_raise_no_toast()
    {
        var system = new SystemTestHarness();
        var toasts = Toasts(system.Vm);

        await system.Show(With(2, _first));

        Assert.True(system.Vm.ShowSelfHealLine);
        Assert.Empty(toasts);
    }

    [Fact]
    public async Task A_draft_written_while_the_app_is_open_raises_one_toast_however_often_it_is_read()
    {
        var system = new SystemTestHarness();
        var toasts = Toasts(system.Vm);
        await system.Show(A.Status());

        system.Vm.Show(_api, With(1, _first));
        system.Vm.Show(_api, With(1, _first));
        system.Vm.Show(_api, With(1, _first));

        Assert.Equal([Folder], toasts);
    }

    [Fact]
    public async Task A_newer_draft_beside_older_ones_raises_one_more_toast()
    {
        var system = new SystemTestHarness();
        var toasts = Toasts(system.Vm);
        await system.Show(With(2, _first));

        system.Vm.Show(_api, With(3, _first.AddMinutes(6)));
        system.Vm.Show(_api, With(3, _first.AddMinutes(6)));

        Assert.Equal([Folder], toasts);
    }

    [Fact]
    public async Task Deleting_the_newest_draft_makes_no_older_one_news()
    {
        var system = new SystemTestHarness();
        var toasts = Toasts(system.Vm);
        await system.Show(With(2, _first));

        system.Vm.Show(_api, With(1, _first.AddHours(-1)));
        system.Vm.Show(_api, A.Status());
        system.Vm.Show(_api, With(1, _first.AddHours(-1)));

        Assert.Empty(toasts);
    }

    [Fact]
    public async Task A_folder_that_becomes_readable_shows_its_old_drafts_without_a_toast()
    {
        var system = new SystemTestHarness();
        var toasts = Toasts(system.Vm);
        await system.Show(Unreadable());

        system.Vm.Show(_api, With(2, _first));

        Assert.Empty(toasts);
        Assert.StartsWith("Self-heal left 2 drafts", system.Vm.SelfHealLine, StringComparison.Ordinal);
    }

    [Fact]
    public Task The_shell_shows_the_toast_once_for_a_new_draft() => UiThread.Run(async () =>
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        shell.Health.Show(_api, A.Status());
        Assert.False(shell.Toast.IsShown);

        shell.Health.Show(_api, With(1, _first));

        Assert.True(shell.Toast.IsShown);
        Assert.Equal(Labels.SelfHealToast(Folder), shell.Toast.Text);
        Assert.False(shell.Toast.HasUndo);
    }, Token);

    [Fact]
    public Task The_shell_shows_no_toast_for_a_draft_from_before_it_opened() => UiThread.Run(async () =>
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);

        shell.Health.Show(_api, With(1, _first));
        shell.Health.Show(_api, With(1, _first));

        Assert.False(shell.Toast.IsShown);
    }, Token);
}
