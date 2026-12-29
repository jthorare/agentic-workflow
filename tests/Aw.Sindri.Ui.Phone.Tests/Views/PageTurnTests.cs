using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>When the phone is told that another page came up, so that VoiceOver's place goes to its title.</summary>
[Trait("Lane", "integration")]
public sealed class PageTurnTests
{
    private const string TitleId = "PageTitle";

    [Fact]
    public Task A_page_that_opens_or_is_left_is_told_once_with_its_title_up() => OnUi(() =>
    {
        Action<PhonePage>? show = null;
        var told = new List<string>();
        Window? window = null;
        var home = new HomeViewModel(
            PhoneRig.Studio,
            static () => Task.CompletedTask,
            static () => { },
            open =>
            {
                show = open;
                return [Page("Usage"), Page("Needs you")];
            })
        {
            PageChanged = () => told.Add(Title(window!)),
        };
        var view = new PhoneView();
        view.Slot.Content = home;
        window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(told);

        show!(Page("New agent"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["New agent"], told);

        // what a start that works does: the session takes the form's place
        show(Page("Retry the order export"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["New agent", "Retry the order export"], told);

        // a refresh moves nothing
        home.Redraw();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, told.Count);

        home.CloseSheet.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["New agent", "Retry the order export", "Usage"], told);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public void A_connected_computer_tells_the_phone()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));

        rig.Run(async () =>
        {
            await rig.Paired(PhoneRig.Studio);
            await rig.Tap();

            (await rig.Until<HomeViewModel>()).PageChanged();

            Assert.Equal(1, rig.System.PagesChanged);
        });
    }

    private static PhonePage Page(string label) => new(label, new StubTab(), static () => new Panel());

    // the one title VoiceOver can find
    private static string Title(Window window) =>
        Assert.Single(
            window.GetVisualDescendants().OfType<TextBlock>(),
            static t => t.IsEffectivelyVisible && string.Equals(AutomationProperties.GetAutomationId(t), TitleId, StringComparison.Ordinal)).Text ?? string.Empty;

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PageTurnTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);

    private sealed class StubTab : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => { });
    }
}
