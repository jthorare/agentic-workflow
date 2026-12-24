using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6316: the "Link pull request" row of the card detail panel, with the keyboard and with a press.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardLinkPrViewTests
{
    private const string Refused = "acme/app#42 is held by the card crd_9";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Enter_links_the_pull_request_and_the_focus_goes_to_its_Open_button() => OnPanel(window =>
    {
        _server.SeedBoards(Board("acme/app#42"));   // what the server answers after the link
        Type(window, "#42");
        Press(window, PhysicalKey.Enter);
        FrameFile.Save(window, "link-pr-linked");

        Assert.Equal(new LinkBoardCardBody("crd_1", "pr", "acme/app#42", Primary: true), Assert.Single(_server.LinkedCards));
        Assert.False(Named<StackPanel>(window, "DetailPrSection").IsEffectivelyVisible);
        Assert.Same(Named<Button>(window, "DetailPrOpen"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task A_refusal_stands_at_the_field_and_the_focus_goes_back_to_the_text() => OnPanel(window =>
    {
        _server.BoardWriteError = new Error("SND-CARD-001", ErrorKind.Conflict, Refused);
        Type(window, "#42");
        Assert.True(Named<Button>(window, "DetailPrLink").Focus(NavigationMethod.Tab));
        Press(window, PhysicalKey.Space);
        FrameFile.Save(window, "link-pr-refused");

        var box = Named<TextBox>(window, "DetailPrBox");
        Assert.Equal(("#42", Refused), (box.Text, Named<TextBlock>(window, "DetailPrNote").Text));
        Assert.True(Named<TextBlock>(window, "DetailPrNote").IsEffectivelyVisible);
        Assert.Same(box, window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task Text_that_is_no_pull_request_says_so_at_the_field() => OnPanel(window =>
    {
        Type(window, "the login one");
        Press(window, PhysicalKey.Enter);
        FrameFile.Save(window, "link-pr-unread");

        Assert.Empty(_server.LinkedCards);
        Assert.StartsWith("This is no pull request", Named<TextBlock>(window, "DetailPrNote").Text, StringComparison.Ordinal);
        Assert.Same(Named<TextBox>(window, "DetailPrBox"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task The_button_is_off_until_something_is_typed() => OnPanel(static window =>
    {
        Assert.Equal("Link pull request", Named<Button>(window, "DetailPrLink").Content);
        Assert.False(Named<Button>(window, "DetailPrLink").IsEffectivelyEnabled);
        Type(window, "#42");
        Assert.True(Named<Button>(window, "DetailPrLink").IsEffectivelyEnabled);
    });

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Type(Window window, string text)
    {
        Assert.True(Named<TextBox>(window, "DetailPrBox").Focus(NavigationMethod.Tab));
        window.KeyTextInput(text);
        Settle(window);
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static ComposedBoardView Board(string? pr)
    {
        var served = BoardSamples.Card("crd_1", "In Progress", "Fix the login");
        return BoardSamples.Board([served with { Card = served.Card with { PrimaryPr = pr } }], [], leftBehind: 0, github: null);
    }

    private async Task OnPanel(Action<Window> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardLinkPrViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(Board(pr: null));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardCardDetailPanel { DataContext = hub }, Width = 400, Height = 860 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                Settle(window);
                FrameFile.Save(window, "link-pr");
                body(window);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
