using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>The Projects polish (#3719): a quiet Linear line with Connect instead of a red box, state chips on the sheet, and the note in the one edit form.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsPolishFramesTests : FrameHost
{
    private const string Attached = "prj_00000000000000000000000008";

    private static bool Shown(Window window, string name) =>
        window.GetVisualDescendants().OfType<Control>().Any(c => string.Equals(c.Name, name, StringComparison.Ordinal) && c.IsEffectivelyVisible);

    private async Task<(ShellWindow Window, ShellViewModel Shell)> OnProjects()
    {
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        return (window, shell);
    }

    [Fact]
    public Task Linear_not_connected_shows_one_quiet_line_with_Connect_and_no_red_box_3719() => OnUi(async () =>
    {
        var list = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!;
        list["empty"] = "Linear isn't set up.";
        list["emptyCode"] = "linear-missing";
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());

        var (window, _) = await OnProjects();

        Assert.Equal((true, true, false), (Shown(window, "ProjectsLinearNoteText"), Shown(window, "ProjectsConnectNote"), Shown(window, "ProjectsBanner")));
    });

    private static Color ColorOf(Window window, string key) =>
        Assert.IsType<ISolidColorBrush>(window.TryFindResource(key, window.ActualThemeVariant, out var brush) ? brush : null, exactMatch: false).Color;

    private static (Color Background, Color Border, Color Dot) BannerLook(Window window)
    {
        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "ProjectsBanner", StringComparison.Ordinal));
        var dot = banner.GetVisualDescendants().OfType<Ellipse>().Single(e => string.Equals(e.Name, "ProjectsBannerDot", StringComparison.Ordinal));
        return (Assert.IsType<ISolidColorBrush>(banner.Background, exactMatch: false).Color, Assert.IsType<ISolidColorBrush>(banner.BorderBrush, exactMatch: false).Color, Assert.IsType<ISolidColorBrush>(dot.Fill, exactMatch: false).Color);
    }

    private async Task<ShellWindow> BannerWith(string sentence, string? tone)
    {
        var list = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!;
        list["empty"] = sentence;
        list["emptyCode"] = null;
        list["emptyTone"] = tone;
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        var (window, _) = await OnProjects();
        Settle(window);
        return window;
    }

    [Fact]
    public Task Still_syncing_over_the_rows_is_a_neutral_note_not_the_red_banner_4588() => OnUi(async () =>
    {
        var window = await BannerWith("Linear is still syncing. Projects you lead show up when it's done.", "note");

        Assert.True(Shown(window, "ProjectsBanner"));
        Assert.Equal((ColorOf(window, "Brush.Surface1"), ColorOf(window, "Brush.Hairline"), ColorOf(window, "Brush.InkSubtle")), BannerLook(window));
    });

    [Fact]
    public Task An_error_over_the_rows_keeps_the_red_banner_4588() => OnUi(async () =>
    {
        var window = await BannerWith("Linear and GitHub data unavailable: Context is not answering", "error");

        Assert.True(Shown(window, "ProjectsBanner"));
        Assert.Equal((ColorOf(window, "Brush.ErrorSoft"), ColorOf(window, "Brush.Error"), ColorOf(window, "Brush.Error")), BannerLook(window));
    });

    private static Border BannerOf(Window window) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "ProjectsBanner", StringComparison.Ordinal));

    [Theory]
    [InlineData("note")]
    [InlineData("error")]
    public Task The_banner_keeps_its_own_padding_and_not_the_shell_banner_class_4620(string tone) => OnUi(async () =>
    {
        var window = await BannerWith("Linear is still syncing.", tone);

        var banner = BannerOf(window);

        Assert.Equal((false, new Thickness(24, 10)), (banner.Classes.Contains("banner"), banner.Padding));
    });

    [Fact]
    public Task The_sheet_shows_a_row_of_state_chips_and_no_Set_state_button_3719() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();
        shell.Projects.RequestOpen(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(Attached)));
        await Until(window, () => shell.ProjectSheet.IsShown, "the project sheet never showed");

        var chips = window.GetVisualDescendants().OfType<Button>().Where(b => string.Equals(b.Name, "ProjectStateChip", StringComparison.Ordinal) && b.IsEffectivelyVisible).ToList();

        Assert.Equal((6, false), (chips.Count, Shown(window, "ProjectSetState")));
    });

    [Fact]
    public Task The_edit_form_holds_the_note_beside_the_other_fields_3719() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();
        shell.Projects.RequestOpen(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(Attached)));
        await Until(window, () => shell.ProjectSheet.IsShown, "the project sheet never showed");

        shell.ProjectSheet.BeginEdit();
        Settle(window);

        Assert.True(Shown(window, "ProjectEditNotes"));
    });
}
