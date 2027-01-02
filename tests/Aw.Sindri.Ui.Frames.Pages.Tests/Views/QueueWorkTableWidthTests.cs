using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>The Work table at 1000 px (the window minimum) and 1280 px (issue 2551): the columns left are the ones with something to say, Age is always there, right-aligned and muted, and the id is not in the title.</summary>
[Lane(TestLane.Integration)]
public sealed partial class QueueWorkTableWidthTests : FrameHost
{
    // The fixture queue with every row's repo taken out: no golden has rows without a repo.
    private static RouteAnswer NoRepos() =>
        new(System.Net.HttpStatusCode.OK, RepoValue.Replace(GoldenFiles.UiScenarios("queue", "fixture"), "\"repo\": null"));

    [GeneratedRegex("\"repo\": *\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RepoValue { get; }

    private async Task<(Window Window, Grid Header)> Table(double width)
    {
        var (window, shell) = await Connected(s => !s.Queue.IsLoading, width: width, height: 800);
        shell.GoTo(PageId.Work);
        Settle(window);
        return (window, Named<Grid>(window, "QueueHeader"));
    }

    private static List<string?> Shown(Grid header) => [.. header.Children.OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text)];

    [Fact]
    public Task At_1280_px_the_empty_repo_column_is_gone_and_age_stays() => OnUi(async () =>
    {
        Server.QueueView = NoRepos();
        var (window, header) = await Table(1280);

        Assert.Equal(["Title", "Status", "Stage", "Age"], Shown(header), StringComparer.Ordinal);
        Assert.False(Visible(window, "QueueFooter"));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Control>(), c => c.Name == "IdText");
        Frame(window, "work-table-1280");
    });

    // #2551 qa: at 1000 px Stage was dropped while ~270 px of the table sat empty. The drop follows the room the columns need, not the window's width.
    [Fact]
    public Task At_1000_px_stage_stays_when_there_is_room_and_age_is_right_aligned_and_muted() => OnUi(async () =>
    {
        Server.QueueView = NoRepos();
        var (window, header) = await Table(1000);

        Assert.Equal(["Title", "Status", "Stage", "Age"], Shown(header), StringComparer.Ordinal);
        var age = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "AgeText" && t.IsEffectivelyVisible);
        Assert.Equal(TextAlignment.Right, age.TextAlignment);
        Assert.Contains("subtle", age.Classes, StringComparer.Ordinal);
        Frame(window, "work-table-1000");
    });

    // #2551 qa: Age's header was left-aligned while its values were right-aligned: the header's right edge is the values'.
    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    public Task Age_header_and_values_share_their_right_edge_at(int width) => OnUi(async () =>
    {
        Server.QueueView = NoRepos();
        var (window, header) = await Table(width);

        var head = header.Children.OfType<TextBlock>().First(t => string.Equals(t.Text, "Age", StringComparison.Ordinal));
        var value = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "AgeText" && t.IsEffectivelyVisible);
        var headEdge = head.TranslatePoint(new Point(head.Bounds.Width, 0), window)!.Value.X;
        var valueEdge = value.TranslatePoint(new Point(value.Bounds.Width, 0), window)!.Value.X;
        Assert.InRange(Math.Abs(headEdge - valueEdge), 0, 1);
        Assert.Equal(HorizontalAlignment.Right, head.HorizontalAlignment);
        Assert.Equal(HorizontalAlignment.Right, value.HorizontalAlignment);
    });

    // qa (#2551): FooterText changed without telling the view, so a footer that came with a LATER read never showed.
    [Fact]
    public Task The_footer_shows_when_a_later_read_finds_the_views_behind() => OnUi(async () =>
    {
        var (window, shell) = await Connected(s => !s.Queue.IsLoading, width: 1280, height: 800);
        shell.GoTo(PageId.Work);
        Settle(window);
        Assert.False(Visible(window, "QueueFooter"));

        var behind = BehindJson(GoldenFiles.UiScenarios("queue", "fixture"));
        Server.QueueView = new RouteAnswer(System.Net.HttpStatusCode.OK, behind);
        await shell.Queue.Refresh(shell.Queue.LastUrl!, Token);
        Settle(window);

        Assert.True(Visible(window, "QueueFooter"), "the footer never showed");
        Assert.StartsWith("Updated ", Named<TextBlock>(window, "QueueFooter").Text, StringComparison.Ordinal);
    });

    private static string BehindJson(string queueJson)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(queueJson)!;   // why: the golden is a JSON document
        var asOf = node["asOf"]!.AsObject();
        asOf["cursor"] = 1;
        asOf["ledgerHead"] = 5;
        asOf["projectedAt"] = "2026-10-11T11:55:00.0000000Z";
        return node.ToJsonString();
    }

    // The Create item link under the empty line does what the button at the top right does.
    [Fact]
    public Task The_create_item_link_in_the_empty_state_opens_the_form() => OnUi(async () =>
    {
        Server.QueueView = new RouteAnswer(System.Net.HttpStatusCode.OK, GoldenFiles.UiScenarios("queue", "empty"));
        var (window, shell) = await Connected(s => !s.Queue.IsLoading, width: 1280, height: 800);
        shell.GoTo(PageId.Work);
        Settle(window);

        Named<Button>(window, "QueueCreateLink").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.True(shell.Create.IsOpen);
    });

    // The header follows a refresh that brings the first repo: the page replans when ShowsRepoColumn changes.
    [Fact]
    public Task The_header_gains_the_repo_column_when_a_later_read_brings_a_repo() => OnUi(async () =>
    {
        Server.QueueView = NoRepos();
        var (window, header) = await Table(1280);
        Assert.DoesNotContain("Repo", Shown(header), StringComparer.Ordinal);

        Server.QueueView = new RouteAnswer(System.Net.HttpStatusCode.OK, GoldenFiles.UiScenarios("queue", "fixture"));
        var shell = (ViewModels.Shell.ShellViewModel)window.DataContext!;
        await shell.Queue.Refresh(shell.Queue.LastUrl!, Token);
        Settle(window);

        Assert.Contains("Repo", Shown(header), StringComparer.Ordinal);
    });

    // #2737: column header text sits vertically centred in its 36 px Border.phead band, not pinned to the top.
    [Fact]
    public Task Column_header_text_is_centred_vertically_in_its_band() => OnUi(async () =>
    {
        var (_, header) = await Table(1280);
        var band = Assert.IsType<Border>(header.Parent);
        var title = header.Children.OfType<TextBlock>().First(t => string.Equals(t.Text, "Title", StringComparison.Ordinal));
        var top = title.TranslatePoint(default, band)!.Value.Y;   // why: title is inside band
        var bottom = band.Bounds.Height - (top + title.TextLayout.Height);

        Assert.InRange(Math.Abs(top - bottom), 0, 2.0);
    });

    // #2737: the last open row closes at one default row height above the 12 px group gap, and the Closed fold's divider shows in both states.
    [Fact]
    public Task The_last_open_row_keeps_its_row_height_and_the_closed_divider_shows_in_both_states() => OnUi(async () =>
    {
        ServeClosedItems();
        var (window, shell) = await Connected(s => !s.Queue.IsLoading && s.Queue.ShowsClosed, width: 1280, height: 800);
        shell.GoTo(PageId.Work);
        Settle(window);

        var rowHeight = Assert.IsType<double>(window.FindResource("Row.Height.Default"));
        var lastRow = Named<ItemsControl>(window, "QueueGroups").GetVisualDescendants().OfType<Ui.Views.Queue.ItemRow>().Last(r => r.IsEffectivelyVisible);
        Assert.Equal(rowHeight, Math.Round(lastRow.Bounds.Height, 2, MidpointRounding.AwayFromZero));
        var closingBorder = lastRow.GetVisualAncestors().OfType<Border>()
            .FirstOrDefault(b => b.BorderThickness.Bottom > 0 && b.BorderBrush is not null && !b.Classes.Contains("panel") && !b.Classes.Contains("phead"));
        Assert.NotNull(closingBorder);

        var closedToggle = Named<ToggleButton>(window, "QueueClosedToggle");
        var rule = closedToggle.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "GroupRule", StringComparison.Ordinal));
        Assert.True(rule.BorderThickness.Top > 0 && rule.BorderBrush is ISolidColorBrush { Color.A: > 0 }, "closed divider missing while collapsed");

        await shell.ToggleClosed(Token);
        Settle(window);
        Assert.True(rule.BorderThickness.Top > 0 && rule.BorderBrush is ISolidColorBrush { Color.A: > 0 }, "closed divider vanished while open");
    });

    // #2737: with the Closed fold open a closed age reads in full, and the open rows keep their Stage column.
    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task A_closed_age_reads_in_full_and_the_stage_column_stays(int width) => OnUi(async () =>
    {
        ServeClosedItems();
        var (window, shell) = await Connected(s => !s.Queue.IsLoading && s.Queue.ShowsClosed, width: width, height: 800);
        shell.GoTo(PageId.Work);
        Settle(window);
        var before = Named<Grid>(window, "QueueHeader").ColumnDefinitions[3].Width.Value;

        await shell.ToggleClosed(Token);
        Settle(window);

        Assert.Equal(before, Named<Grid>(window, "QueueHeader").ColumnDefinitions[3].Width.Value);
        var ages = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => string.Equals(t.Name, "AgeText", StringComparison.Ordinal) && t.IsEffectivelyVisible && t.Text?.StartsWith("closed ", StringComparison.Ordinal) == true).ToList();
        Assert.NotEmpty(ages);
        Assert.All(ages, age => Assert.True(age.Bounds.Width >= age.TextLayout.WidthIncludingTrailingWhitespace - 0.5, age.Text + " is cut at " + age.Bounds.Width.ToString(CultureInfo.InvariantCulture)));
    });

    private void ServeClosedItems()
    {
        Server.ListItemsBody = state =>
        {
            ItemSummaryView[] items = string.Equals(state, "done", StringComparison.Ordinal)
                ? [new ItemSummaryView("ITM-C1", "Closed item", Repo: "acme/app", State: "done", Step: null, Since: A.Noon.AddHours(-12).AddMinutes(-49), PrimaryAction: null, Actions: [])]
                : [];
            var list = new ItemListView(items, Empty: null, new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false));
            return new RouteAnswer(System.Net.HttpStatusCode.OK, JsonSerializer.Serialize(list, SindriApiClient.Json));
        };
    }
}
