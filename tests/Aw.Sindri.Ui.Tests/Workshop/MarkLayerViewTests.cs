using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 7048 by clicks and keys: the layer takes each press before the page, Esc gives the page back, and Enter sends.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class MarkLayerViewTests
{
    private readonly FakeSindriApi _server = new();
    private readonly FakeMarkablePage _page = new() { Shows = PagePictures.Of(ground: 255, others: 900, other: 20) };
    private int _pressed;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_press_while_marking_names_the_part_and_the_page_gets_nothing() => OnPage((window, marking) =>
    {
        Click(window, new Point(100, 100));
        Assert.Equal(1, _pressed);
        Start(window, marking);

        Click(window, new Point(100, 200));

        Assert.Equal(1, _pressed);
        Assert.Equal("(0.250000, 0.500000)", _page.Asked[^1]);
        Assert.True(marking.HasPart);
        var outline = Find<Border>(window, "MarkOutline");
        Assert.Equal(new Point(100, 200), new Point(Canvas.GetLeft(outline), Canvas.GetTop(outline)));
        Assert.Equal(40, outline.Width, 6);
        Assert.Equal(20, outline.Height, 6);
        FrameFile.Save(window, "workshop-fault-marked");
    });

    [Fact]
    public Task The_form_shows_the_text_and_the_picture_and_leaves_the_picture_out_on_a_press() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        Assert.Equal(marking.Details, Find<TextBox>(window, "FaultDetails").Text);
        Assert.NotNull(Find<Image>(window, "FaultPicture").Source);
        Assert.True(Find<Image>(window, "FaultPicture").IsEffectivelyVisible);

        Press(window, "FaultPictureButton");

        Assert.False(marking.SendsPicture);
        Assert.False(Find<Image>(window, "FaultPicture").IsEffectivelyVisible);
    });

    [Fact]
    public Task Esc_leaves_marking_and_the_page_takes_presses_again() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Key(window, PhysicalKey.Escape);
        Assert.False(marking.IsMarking);

        Click(window, new Point(100, 100));

        Assert.Equal(1, _pressed);
    });

    [Fact]
    public Task After_the_mark_the_sentence_is_typed_at_once_and_Enter_sends_it() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        window.KeyTextInput("Does nothing");
        Settle(window);

        Key(window, PhysicalKey.Enter);

        Assert.Equal("Does nothing", Assert.Single(_server.AddedCards).Title);
        Assert.True(marking.WasSent);
        Assert.True(Find<TextBlock>(window, "FaultSentLine").IsEffectivelyVisible);
        FrameFile.Save(window, "workshop-fault-sent");
    });

    [Fact]
    public Task Esc_in_the_sentence_leaves_marking_too() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        Key(window, PhysicalKey.Escape);

        Assert.False(marking.IsMarking);
    });

    [Fact]
    public Task A_press_on_the_picture_shows_it_large_over_the_page_and_a_press_closes_it() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        Press(window, "FaultLarge");
        Assert.NotNull(Find<Image>(window, "MarkPicture").Source);
        Assert.True(Find<Image>(window, "MarkPicture").IsEffectivelyVisible);
        var asked = _page.Asked.Count;

        Click(window, new Point(100, 200));

        Assert.Equal((false, asked, 0), (marking.ShowsLarge, _page.Asked.Count, _pressed));
        Assert.False(Find<Image>(window, "MarkPicture").IsEffectivelyVisible);
    });

    [Fact]
    public Task Words_typed_into_the_text_stay_and_can_be_taken_back() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        var made = marking.Details;
        Find<TextBox>(window, "FaultDetails").Text = "My own words";
        Settle(window);

        Click(window, new Point(300, 300));
        Assert.Equal("My own words", marking.Details);
        Press(window, "FaultUndo");

        Assert.Equal(made, Find<TextBox>(window, "FaultDetails").Text);
        Assert.False(Find<Button>(window, "FaultUndo").IsEffectivelyVisible);
    });

    private static void Start(Window window, FaultMarkViewModel marking)
    {
        _ = marking.Start(Token);
        Settle(window);
    }

    private static T Find<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Press(Window window, string button)
    {
        var target = Find<Button>(window, button);
        Click(window, target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window) ?? default);
    }

    private static void Click(Window window, Point at)
    {
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private static void Key(Window window, PhysicalKey key)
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

    private async Task OnPage(Action<Window, FaultMarkViewModel> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MarkLayerViewTests).Assembly).Dispatch(() =>
        {
            _server.SeedBoards(BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github));
            var marking = new FaultMarkViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), () => _page, TimeProvider.System);
            var app = new Button { Content = "The running app", HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            app.Click += (_, _) => _pressed++;
            var form = new FaultForm { DataContext = marking, Margin = new Thickness(12) };
            Grid.SetColumn(form, 1);
            var window = new Window
            {
                Width = 700,
                Height = 720,
                Content = new Grid { ColumnDefinitions = new("400,*"), Children = { new Panel { Height = 400, VerticalAlignment = VerticalAlignment.Top, Children = { app, new MarkLayer { DataContext = marking } } }, form } },
            };
            try
            {
                window.Show();
                Settle(window);
                body(window, marking);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
