using Avalonia.Controls;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Views;

/// <summary>
/// The window while the app starts Sindri and while it is away (first-run spec §4.1; issues 3663, 3672, 3688, 3703), at
/// the default and the smallest width. AW_UI_FRAMES=1 keeps the frames as 3663-*.png.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class StartingStatesViewTests : FrameHost
{
    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task While_sindri_starts_every_word_says_Starting_and_the_line_counts_the_seconds(int width) => OnUi(async () =>
    {
        (ServeUp, Starter) = (false, new SilentStarter());
        var (window, shell) = await Connected(width: width, height: 700);
        var bar = Named<TopBar>(window, "TopBar");

        Seconds(window, 4);
        Frame(window, Name("starting", width), "3663-");
        Assert.Equal(
            ("Starting", "Starting", "Waiting for Sindri · 4 s", "Starting (4 s)"),
            (Text(window, "NotRunningText"), Text(bar, "HealthPillText"), Text(window, "StartDetailsText"), shell.Pill.ProcessWord));
        Assert.Equal((false, false, false), (shell.Pill.IsDown, Visible(window, "NotRunningMark"), Visible(bar, "PillGlyph")));
        Assert.Equal((true, true), (Visible(window, "StartingSpinner"), Visible(bar, "PillSpinner")));

        Seconds(window, 13);
        Frame(window, Name("still-starting", width), "3663-");
        Assert.Equal("Still starting · 17 s", Text(window, "StartDetailsText"));

        Seconds(window, 13);
        Frame(window, Name("failed", width), "3663-");
        Assert.Equal(("Not running", "Not running", "Retry"), (Text(window, "NotRunningText"), Text(bar, "HealthPillText"), shell.Start.Primary));
        Assert.Equal((true, false, false), (shell.Pill.IsDown, Visible(window, "StartingSpinner"), Visible(bar, "PillSpinner")));
        Assert.DoesNotContain("Waiting", Text(window, "StartDetailsText"), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task A_later_outage_keeps_the_tab_you_were_on_selected_and_the_tabs_clickable(int width) => OnUi(async () =>
    {
        Starter = new SilentStarter();
        var (window, shell) = await Connected(width: width, height: 700);
        var bar = Named<TopBar>(window, "TopBar");
        var tabs = Named<ListBox>(bar, "Navigation");

        Records.Remove();
        await Until(window, () =>
        {
            Clock.Advance(HealthViewModel.RetryEvery);
            return shell.State == ShellState.NotRunning;
        });
        Frame(window, Name("outage", width), "3663-");
        Assert.Equal(("Not running", PageId.Home, true), (Text(window, "NotRunningText"), ((NavEntry)tabs.SelectedItem!).Page, tabs.IsEffectivelyEnabled));

        tabs.SelectedIndex = 1;
        Settle(window);
        Assert.Equal((shell.Navigation[1].Page, true), (shell.CurrentPage, Visible(window, "NotRunningPanel")));
    });

    private static string Name(string state, int width) => state + "-" + width.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Text(Avalonia.Visual within, string name) => Named<TextBlock>(within, name).Text ?? string.Empty;

    private void Seconds(Window window, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            Clock.Advance(TimeSpan.FromSeconds(1));
            Settle(window);
        }
    }

    private sealed class SilentStarter : ISindriStarter
    {
        public event EventHandler<SindriExitedEventArgs>? Exited { add { } remove { } }

        public int Launch => 1;

        public string LogPath => "/logs/serve.log";

        public Result<SindriStartOutcome> Start() => SindriStartOutcome.Started;

        public void Release()
        {
        }

        public DateTimeOffset? StartedAt(int pid) => null;

        public bool IsRunning(int pid, DateTimeOffset? startedAt) => false;

        public string? LastError() => null;
    }
}
