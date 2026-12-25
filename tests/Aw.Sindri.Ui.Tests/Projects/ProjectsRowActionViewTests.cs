using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.Views.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The inline state picker in a window (#2962): Enter saves what is highlighted.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsRowActionViewTests : FrameHost
{
    private const string Mobile = "prj_00000000000000000000000008";

    private readonly ProjectsFixture _f = new();

    [Fact]
    public Task An_arrow_on_a_focused_choice_takes_focus_back_to_the_picker() => OnUi(async () =>
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        var window = new Window { Width = 1200, Height = 900, Content = new ProjectsPage { DataContext = page } };
        window.Show();
        try
        {
            Assert.True(page.Select(Mobile));
            Assert.True(page.Press("S"));
            Settle(window);
            var backlog = window.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is ProjectPickerOption);
            Assert.True(backlog.Focus(NavigationMethod.Tab));

            backlog.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down, Source = backlog });
            Settle(window);

            Assert.Same(Named<Border>(window, "ProjectRowAction"), window.FocusManager?.GetFocusedElement());
        }
        finally
        {
            window.Close();
        }
    });
}
