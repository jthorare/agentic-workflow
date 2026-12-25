using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The 360 px list beside an open terminal (agents spec §15.3, issue 6566): each row gives most of its width to the session's name, so two sessions can be told apart.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsListBesidePaneTests
{
    private const string LongName = "a name long enough to fill the whole list";
    private const double LiveNameAtLeast = 100;
    private const double EndedNameAtLeast = 120;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    // Three live sessions and one that ended, each with a name longer than the list is wide.
    private static JsonNode LongNames() => AgentsPageFixture.Edited(list =>
    {
        list["recentlyEnded"] = AgentsPageFixture.Golden("sessions", "recently-ended")["recentlyEnded"]!.DeepClone();   // why: the golden has the list
        foreach (var session in list["sessions"]!.AsArray().Append(list["recentlyEnded"]![0]!["session"]))   // why: both goldens have these
        {
            session!["title"] = LongName;   // why: no entry of either list is null
        }
    });

    private static double NameWidth(Control row, string name) =>
        row.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && string.Equals(t.Text, name, StringComparison.Ordinal)).Bounds.Width;

    [Fact]
    public async Task With_a_terminal_open_every_row_keeps_room_for_its_name()
    {
        var f = new AgentsPageFixture();
        f.Serve(LongNames());
        var page = await f.Shown(Token);
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AgentsListBesidePaneTests).Assembly).Dispatch(() =>
        {
            var window = new Window { Content = new AgentsPage { DataContext = page }, Width = 1440, Height = 900 };
            try
            {
                window.Show();
                page.ToggleEnded();
                _ = page.Press("J");
                _ = page.Press("Enter");
                Settle(window);

                var live = window.GetVisualDescendants().OfType<SessionRow>().Where(r => r.IsEffectivelyVisible)
                    .Select(r => NameWidth(r, ((SessionRowViewModel)r.DataContext!).TitleText)).ToList();   // why: a drawn row has its view model
                var ended = window.GetVisualDescendants().OfType<EndedSessionRow>().Where(r => r.IsEffectivelyVisible)
                    .Select(r => NameWidth(r, ((EndedSessionViewModel)r.DataContext!).TitleText)).ToList();   // why: a drawn row has its view model

                Assert.True(page.IsTerminalOpen);
                Assert.Equal(3, live.Count);
                Assert.All(live, width => Assert.True(width >= LiveNameAtLeast, string.Create(CultureInfo.InvariantCulture, $"a live row's name has {width} px")));
                _ = Assert.Single(ended);
                Assert.All(ended, width => Assert.True(width >= EndedNameAtLeast, string.Create(CultureInfo.InvariantCulture, $"an ended row's name has {width} px")));
            }
            finally
            {
                page.CloseTerminal();
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
    }
}
