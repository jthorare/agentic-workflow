using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Linear;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.ViewModels.Missions;
using Aw.Sindri.Ui.Views.Missions;

namespace Aw.Sindri.Ui.Tests.Missions;

/// <summary>Headless Avalonia tests for <see cref="MissionMilestoneView"/> at 1000 px and 1.3x text (issue 6110).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class MissionMilestoneViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private const string MilestoneKey = "linear:milestone/11111111-1111-4111-8111-111111111111";

    private const string GoodBody = """
        {
          "milestone": {
            "key": "linear:milestone/11111111-1111-4111-8111-111111111111",
            "name": "Ship checkout",
            "project": "Checkout",
            "url": "https://linear.app/acme/project/checkout",
            "targetDate": "2026-04-15"
          },
          "issues": [
            { "key": "ENG-1", "title": "S1: Schema", "state": "Done", "stateType": "completed" }
          ]
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Renders_milestone_and_stages_within_1000px_at_largest_text_and_opens_Linear() =>
        InWindow((window, vm, _, launcher) =>
        {
            vm.Show(
                new LinearMilestoneSummary(MilestoneKey, "Ship checkout", "Checkout", "https://linear.app/acme/project/checkout", "2026-04-15"),
                [new MissionMilestoneStageItem("S1", "Schema", "ENG-1", "Done"), new MissionMilestoneStageItem("S2", "Server")]);
            var resources = Application.Current!.Resources;
            TextScale.Apply(resources, 1.3);
            try
            {
                Settle(window);
                var root = Named<Border>(window, "MilestoneRoot");
                var name = Named<TextBlock>(window, "MilestoneName");
                var count = Named<TextBlock>(window, "MilestoneLinkedCount");
                var open = Named<Button>(window, "MilestoneOpenLinear");

                Assert.Equal(("Ship checkout", "1 of 2 stages in Linear"), (name.Text, count.Text));
                Assert.True(open.IsEffectivelyVisible);
                Assert.True(root.Bounds.Width <= window.Bounds.Width + 0.5);

                open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(window);
                Assert.Equal(["https://linear.app/acme/project/checkout"], launcher.Opened, StringComparer.Ordinal);
            }
            finally
            {
                TextScale.Apply(resources, 1.0);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task Failed_state_shows_Retry_button_that_loads_the_milestone() =>
        InWindow(async (window, vm, api, _) =>
        {
            api.LinearMilestoneAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LINEAR-010", "Offline");
            await vm.Load(_url, MilestoneKey, Token);
            Settle(window);
            var retry = Named<Button>(window, "MilestoneRetry");
            Assert.True(retry.IsEffectivelyVisible);

            api.LinearMilestoneAnswer = new RouteAnswer(HttpStatusCode.OK, GoodBody);
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.True(vm.IsShown);
            Assert.False(retry.IsEffectivelyVisible);
        });

    private static Task InWindow(Func<Window, MissionMilestoneViewModel, FakeSindriApi, FakeLauncher, Task> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MissionMilestoneViewTests).Assembly).Dispatch(async () =>
        {
            var api = new FakeSindriApi();
            var launcher = new FakeLauncher();
            var vm = new MissionMilestoneViewModel(api, launcher);
            var window = new Window { Content = new MissionMilestoneView { DataContext = vm }, Width = 1000, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, vm, api, launcher);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));
}
