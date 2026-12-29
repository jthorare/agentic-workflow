using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The line of a tapped notification on the drawn app: it is spoken once, and a tap brings it into view.</summary>
[Trait("Lane", "integration")]
public sealed class NoticeTapViewTests
{
    private const string Unknown = "ffffffffffffffffffffffffffffffff";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Theory]
    [InlineData("form")]
    [InlineData("remove")]
    [InlineData("list")]
    public Task The_line_is_spoken_once(string page) => OnUi(async () =>
    {
        var note = await Install();
        var window = await Show(678);
        await Go(page);

        await _rig.App.Tapped(string.Equals(page, "list", StringComparison.Ordinal) ? Unknown : note);
        Dispatcher.UIThread.RunJobs();

        _ = Assert.Single(_rig.System.Announced);
        window.Close();
    });

    [Fact]
    public Task A_second_tap_brings_the_card_back_into_view() => OnUi(async () =>
    {
        var note = await Install();
        var window = await Show(360);
        await Go("form");
        await _rig.App.Tapped(note);
        Dispatcher.UIThread.RunJobs();
        var card = window.GetVisualDescendants().OfType<RevealCard>().Single(static c => c.IsEffectivelyVisible);
        var scroll = card.FindAncestorOfType<ScrollViewer>()!;
        scroll.Offset = new Vector(0, scroll.Extent.Height);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Offset.Y > card.Bounds.Height, "the form did not scroll");

        await _rig.App.Tapped(note);
        Dispatcher.UIThread.RunJobs();

        Assert.True(card.TranslatePoint(default, scroll)!.Value.Y >= 0, "the card is above what is seen");
        window.Close();
    });

    private async Task<Window> Show(double height)
    {
        var window = new Window { Width = 381, Height = height, Content = new PhoneView { DataContext = _rig.App } };
        window.Show();
        if (_rig.App.Screen is LockViewModel locked)
        {
            await locked.Unlock.Run();
        }

        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // Opens the page, and lets it stand for longer than the second in which its marked texts are not spoken.
    private async Task Go(string page)
    {
        if (!string.Equals(page, "list", StringComparison.Ordinal))
        {
            if (string.Equals(page, "remove", StringComparison.Ordinal))
            {
                await _rig.On<ComputersViewModel>().ToggleEdit.Run();
                await _rig.Tap();
                await _rig.On<ComputerFormViewModel>().Remove.Run();
            }
            else
            {
                await _rig.On<ComputersViewModel>().Add.Run();
            }
        }

        Dispatcher.UIThread.RunJobs();
        _rig.Clock.Advance(TimeSpan.FromSeconds(2));
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<string> Install()
    {
        await _rig.Paired(PhoneRig.Studio);
        var stored = await _rig.Secrets.Load(PhoneRig.Studio.Id, CancellationToken.None);
        return stored.Paired!.Install.Value;
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NoticeTapViewTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
