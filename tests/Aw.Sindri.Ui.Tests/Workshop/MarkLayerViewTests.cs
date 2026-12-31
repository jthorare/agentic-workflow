using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Issue 7048 by clicks and keys: the layer takes each press before the page, Esc gives the page back, and Enter sends.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed partial class MarkLayerViewTests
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

    [Fact]
    public Task Tab_goes_from_part_to_part_Enter_takes_it_and_Esc_stops() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Key(window, PhysicalKey.Tab);
        Key(window, PhysicalKey.Tab);
        Assert.Equal("(0, 0, 1)", _page.Asked[^1]);
        Assert.True(Find<Border>(window, "MarkOutline").IsVisible);
        Assert.True(Find<TextBlock>(window, "FaultNear").IsEffectivelyVisible);
        Key(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Equal("(0, 0, 0)", _page.Asked[^1]);

        Key(window, PhysicalKey.Enter);
        Assert.True(marking.HasPart);
        Assert.True(Find<TextBox>(window, "FaultSentence").IsFocused);

        Key(window, PhysicalKey.Escape);
        Assert.Equal((false, 0), (marking.IsMarking, _pressed));
    });

    [Fact]
    public Task The_small_picture_is_shrunk_smoothly_so_the_frame_stays_in_it() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));

        Assert.All(["FaultPicture", "MarkPicture"], name => Assert.Equal(BitmapInterpolationMode.HighQuality, RenderOptions.GetBitmapInterpolationMode(Find<Image>(window, name))));
    });

    [Fact]
    public Task Only_make_the_card_shows_its_own_spinner() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        window.KeyTextInput("Broken");
        Settle(window);
        List<(bool, bool, bool)> seen = [];
        marking.PropertyChanged += (_, e) => seen.AddRange(marking.IsSending && string.Equals(e.PropertyName, nameof(marking.CanAdd), StringComparison.Ordinal)
            ? [(Find<BusyButton>(window, "FaultSend").IsBusy, Find<BusyButton>(window, "FaultSend").IsEnabled, Find<BusyButton>(window, "FaultAddOnly").IsBusy)] : []);

        Press(window, "FaultAddOnly");

        Assert.Equal((false, false, true), seen[^1]);
    });

    [Fact]
    public Task Make_the_card_and_start_goes_to_the_end() => OnPage((window, marking) =>
    {
        Start(window, marking);
        Click(window, new Point(100, 200));
        window.KeyTextInput("Broken");
        Settle(window);

        Press(window, "FaultSend");

        Assert.Equal(("crd_new_1", "crd_new_1"), (Assert.Single(_server.Woken).Card, marking.SentCard));
        Assert.Equal("The card is made. Agent started.", Find<TextBlock>(window, "FaultSentLine").Text);
    });

    [Fact]
    public Task A_start_that_fails_leaves_the_card_and_the_person_reads_why() => OnPage((window, marking) =>
    {
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-009", ErrorKind.Unavailable, "no login"));
        Start(window, marking);
        Click(window, new Point(100, 200));
        window.KeyTextInput("Broken");
        Settle(window);

        Press(window, "FaultSend");

        Assert.Equal("Broken", Assert.Single(_server.AddedCards).Title);
        Assert.Equal("crd_new_1", marking.SentCard);
        var line = Find<TextBlock>(window, "FaultSentLine");
        Assert.True(line.IsEffectivelyVisible);
        Assert.Equal("The card is made. The agent's app isn't installed or signed in on this computer. Sign in to it, then try again.", line.Text);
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

    private static void Click(TopLevel window, Point at)
    {
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private static void Key(Window window, PhysicalKey key, RawInputModifiers with = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, with);
        window.KeyReleaseQwerty(key, with);
        Settle(window);
    }

    private static void Settle(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnPage(Action<Window, FaultMarkViewModel> body, bool systemPage = false) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MarkLayerViewTests).Assembly).Dispatch(() =>
        {
            _server.SeedBoards(BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github));
            var marking = new FaultMarkViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), () => _page, new FakeTimeProvider());
            var app = new Button { Content = "The running app", HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            app.Click += (_, _) => _pressed++;
            // Only the stand-in receives real headless input. A native browser cannot attach to a headless window.
            Control surface = systemPage ? new WebSurface { Page = new SystemWebPage(static _ => false), Child = app } : app;
            var form = new FaultForm { DataContext = marking, Margin = new Thickness(12) };
            Grid.SetColumn(form, 1);
            var window = new Window
            {
                Width = 700,
                Height = 720,
                Content = new Grid { ColumnDefinitions = new("400,*"), Children = { new Panel { Height = 400, VerticalAlignment = VerticalAlignment.Top, Children = { surface, new MarkLayer { DataContext = marking } } }, form } },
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
