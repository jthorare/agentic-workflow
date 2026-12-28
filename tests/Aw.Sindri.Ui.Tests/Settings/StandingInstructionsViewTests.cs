using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' standing instructions under the headless platform: names, the Save button and where focus goes.</summary>
[Lane(TestLane.Integration)]
public sealed class StandingInstructionsViewTests
{
    private readonly FakeSindriApi _server = new() { StandingAll = "Write plain English." };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_boxes_are_named_and_Save_wakes_when_something_is_typed() => _ = await HeadlessUnitTestSession
        .GetOrStartForAssembly(typeof(StandingInstructionsViewTests).Assembly)
        .Dispatch(async () =>
        {
            _server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Payments"));
            var card = StandingInstructionsSamples.Card(_server);
            await card.Refresh(Token);
            using var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), _ => { }) { StandingInstructions = card };
            settings.Open(SettingsSection.Instructions);
            var window = new Window { Width = 900, Height = 900, Content = new SettingsView { DataContext = settings } };
            window.Show();
            Settle(window);

            var boxes = All<TextBox>(window).Where(static b => string.Equals(b.Name, "StandingText", StringComparison.Ordinal)).ToList();
            var save = All<Button>(window).First(static b => string.Equals(b.Name, "StandingSave", StringComparison.Ordinal));
            Assert.Equal([Labels.InstructionsAllName, Labels.InstructionsBoardName("Payments")], boxes.Select(static b => AutomationProperties.GetName(b) ?? string.Empty), StringComparer.Ordinal);
            Assert.False(save.IsEffectivelyEnabled);

            boxes[0].Text = "Open draft pull requests.";
            Settle(window);
            Assert.True(save.IsEffectivelyEnabled);
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            Assert.Equal("Open draft pull requests.", _server.StandingAll);
            Assert.True(boxes[0].IsFocused);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return true;
        }, Token);

    [Fact]
    public async Task Undo_after_another_board_is_chosen_brings_nothing_of_the_first() => _ = await HeadlessUnitTestSession
        .GetOrStartForAssembly(typeof(StandingInstructionsViewTests).Assembly)
        .Dispatch(async () =>
        {
            _server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Payments"), StandingInstructionsSamples.Board("brd_2", "Billing"));
            _server.SetStandingBoard("brd_1", "Payments rules.");
            _server.SetStandingBoard("brd_2", "Billing rules.");
            var card = StandingInstructionsSamples.Card(_server);
            await card.Refresh(Token);
            using var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), _ => { }) { StandingInstructions = card };
            settings.Open(SettingsSection.Instructions);
            var window = new Window { Width = 900, Height = 900, Content = new SettingsView { DataContext = settings } };
            window.Show();
            Settle(window);
            _ = BoardBox(window).Focus();
            window.KeyTextInput("Never for Billing. ");
            Settle(window);

            card.SelectedBoard = card.Boards[1];
            Settle(window);
            var box = BoardBox(window);
            box.Undo();
            Settle(window);

            Assert.Equal("Billing rules.", box.Text);
            Assert.False(card.Board!.CanSave);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return true;
        }, Token);

    private static TextBox BoardBox(Window window) => All<TextBox>(window).Last(static b => string.Equals(b.Name, "StandingText", StringComparison.Ordinal));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static IEnumerable<T> All<T>(Window window)
        where T : Control => window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible);
}
