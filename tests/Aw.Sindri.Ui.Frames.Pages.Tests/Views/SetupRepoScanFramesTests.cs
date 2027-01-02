using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Setup;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Setup;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.ViewModels.Setup;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Setup;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>Headless frames of the first-run repo scan and ticking (#3049, first-run spec §4.3) at 1440 and 900.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class SetupRepoScanFramesTests : FrameHost
{
    private async Task<(ShellWindow Window, ShellViewModel Shell)> OnSettings(double width)
    {
        Server.Catalog = RouteAnswer.UiScenarios("commands", "extra-setup-ready");
        Server.SetupAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, SetupFixture.Golden("first-run").ToJsonString());
        var (window, shell) = await Connected(s => s.Setup.Steps.Count > 0 && s.Health.Catalog.For("AddRepo") is not null, width, 900);
        window.SettingsSlot.Content = new SettingsView { DataContext = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), Motion, _ => { }, shell.Setup) };
        shell.GoTo(PageId.Settings);
        Settle(window);
        return (window, shell);
    }

    private static SetupStepRow RepoRow(Window window) =>
        window.GetVisualDescendants().OfType<SetupStepRow>().Single(r => string.Equals(((SetupStepViewModel)r.DataContext!).Id, "repo", StringComparison.Ordinal));

    [Theory]
    [InlineData(1440)]
    [InlineData(900)]
    public Task Scanned_repos_render_with_checkboxes_known_pre_ticked_and_no_side_scroll(double width) => OnUi(async () =>
    {
        Server.ScanReposRows =
        [
            new RepoScanRowView("/work/app", "github.com", "acme/app", Known: true, InProfile: false, Worktrees: 2),
            new RepoScanRowView("/work/web", "github.com", "acme/web", Known: true, InProfile: false, Worktrees: 0),
            new RepoScanRowView("/work/local", Host: null, Slug: null, Known: false, InProfile: false, Worktrees: 0),
        ];
        Server.ScanReposEnd = new RepoScanEndView(Done: true, Folders: 24, Repos: 3, KnownFailed: false);

        var (window, _) = await OnSettings(width);
        var row = RepoRow(window);
        CheckBox[] ticks = [.. row.GetVisualDescendants().OfType<CheckBox>().Where(c => string.Equals(c.Name, "SetupScanRepoTick", StringComparison.Ordinal) && c.IsEffectivelyVisible)];
        var add = Named<Button>(row, "SetupRepoAdd");

        Assert.Equal(3, ticks.Length);
        Assert.Equal([true, true, false], ticks.Select(static t => t.IsChecked == true));
        Assert.Equal(("Add 2 repos", true), (Heard.Name(add), add.IsEnabled));
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Content is not null && s.IsEffectivelyVisible && s.Extent.Height > 0);
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"side scroll at {width}: {scroll.Extent.Width} > {scroll.Viewport.Width}"));
    });

    [Fact]
    public Task A_refused_scan_keeps_the_other_folder_button_in_reach() => OnUi(async () =>
    {
        Server.ScanReposError = RouteAnswer.Problem(System.Net.HttpStatusCode.BadRequest, "SND-SETUP-008", "outside home");

        var (window, _) = await OnSettings(900);
        var row = RepoRow(window);

        Assert.True(Named<Button>(row, "SetupScanOtherFolder").IsEffectivelyVisible);
        Assert.False(Named<Button>(row, "SetupScanAgain").IsVisible);
    });

    [Fact]
    public Task A_finished_scan_can_be_run_again() => OnUi(async () =>
    {
        var (window, _) = await OnSettings(900);
        var row = RepoRow(window);

        var again = Named<Button>(row, "SetupScanAgain");
        Assert.True(again.IsEffectivelyVisible);
        again.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal(2, Server.ScanCalls.Count);
    });
}
