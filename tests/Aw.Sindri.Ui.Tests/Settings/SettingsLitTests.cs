using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Setup;
using Aw.Sindri.Ui.Tests.Theme;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Parity row 76: the setting a search found lights up for a moment and takes the focus when Enter opens its section.</summary>
[Lane(TestLane.Unit)]
public sealed class SettingsLitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task Enter_on_a_search_lights_up_the_setting_it_named() => OnSettings((window, _) =>
    {
        Search(window, "reduce motion");
        Enter(window);

        Assert.Contains("lit", Named(window, "ReduceMotionText").Classes);
    });

    [Fact]
    public Task The_next_search_takes_the_light_away() => OnSettings((window, settings) =>
    {
        Search(window, "reduce motion");
        Enter(window);
        Assert.Contains("lit", Named(window, "ReduceMotionText").Classes);

        settings.Filter = "theme";
        Settle(window);

        Assert.DoesNotContain("lit", Named(window, "ReduceMotionText").Classes);
    });

    [Theory]
    [InlineData("zoom")]
    [InlineData("zoom in")]
    public Task A_search_no_text_holds_in_full_lights_nothing(string words) => OnSettings((window, _) =>
    {
        Search(window, words);
        Enter(window);

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.Classes.Contains("lit"));
    });

    [Fact]
    public Task A_settings_own_label_wins_over_the_heading() => OnSettings((window, _) =>
    {
        Search(window, "th");
        Enter(window);

        Assert.Contains("lit", Named(window, "ThemeText").Classes);
    });

    [Theory]
    [InlineData("reduce motion", "ReduceMotionSwitch")]
    [InlineData("text size", "TextScaleSlider")]
    [InlineData("theme", "ThemeDarkButton")]
    [InlineData("ranked list", "HomeAsRowsSwitch")]
    public Task The_lit_settings_own_control_takes_the_focus(string words, string control) => OnSettings((window, _) =>
    {
        Search(window, words);
        Enter(window);

        Assert.Same(Named<Control>(window, control), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public async Task A_lit_step_title_gives_its_own_step_the_focus()
    {
        var fixture = new SetupFixture();
        fixture.Serve("failed");
        var setup = await fixture.Read(Token);
        var title = setup.Steps.Single(static s => s.IsFailed).Title;

        await OnPage(new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }, setup), (window, _) =>
        {
            Search(window, title);
            Enter(window);

            var lit = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Classes.Contains("lit"));
            var focused = Assert.IsAssignableFrom<Visual>(window.FocusManager?.GetFocusedElement());
            Assert.Equal(title, lit.Text);
            Assert.Contains(focused, lit.GetVisualAncestors());
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_lit_heading_gives_the_focus_to_the_first_control_after_it()
    {
        var server = new FakeSindriApi();
        server.SeedBoards(StandingInstructionsSamples.Board("brd_1", "Payments"));
        var card = StandingInstructionsSamples.Card(server);
        await card.Refresh(Token);

        await OnPage(new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }) { StandingInstructions = card }, (window, _) =>
        {
            Search(window, "one board");
            Enter(window);

            Assert.Same(Named<Control>(window, "StandingBoards"), window.FocusManager?.GetFocusedElement());
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task A_search_that_lights_nothing_never_focuses_a_reset() => OnSettings((window, settings) =>
    {
        settings.SelectLightTheme();
        Settle(window);

        Search(window, "zoom");
        Enter(window);

        Assert.Same(Named<Control>(window, "ThemeDarkButton"), window.FocusManager?.GetFocusedElement());
    });

    [Fact]
    public Task The_light_ends_by_itself_after_two_seconds() => OnSettings(async (window, _) =>
    {
        var view = (SettingsView)window.Content!; // why: the window was built with it
        Assert.Equal(TimeSpan.FromSeconds(2), view.LitFor);
        view.LitFor = TimeSpan.FromMilliseconds(20);
        Search(window, "reduce motion");
        Enter(window);
        var label = Named(window, "ReduceMotionText");

        for (var i = 0; i < 200 && label.Classes.Contains("lit"); i++)
        {
            await Task.Delay(10, Token);
            Settle(window);
        }

        Assert.DoesNotContain("lit", label.Classes);
    });

    [Fact]
    public Task Closing_the_page_takes_the_light_away() => OnSettings((window, _) =>
    {
        Search(window, "reduce motion");
        Enter(window);
        var label = Named(window, "ReduceMotionText");
        Assert.Contains("lit", label.Classes);

        window.Content = null;
        Settle(window);

        Assert.DoesNotContain("lit", label.Classes);
    });

    [Fact]
    public void A_lit_setting_writes_in_ink()
    {
        var foreground = XDocument.Load(Path.Combine(UiSource.Library, "Views", "SettingsView.axaml"))
            .Descendants()
            .Single(static e => string.Equals(e.Attribute("Selector")?.Value, "TextBlock.lit", StringComparison.Ordinal))
            .Elements()
            .Single(static e => string.Equals(e.Attribute("Property")?.Value, "Foreground", StringComparison.Ordinal));

        Assert.Equal("{DynamicResource Brush.Ink}", foreground.Attribute("Value")?.Value);
    }

    [Theory]
    [InlineData("Tokens.axaml")]
    [InlineData("Tokens.Light.axaml")]
    public void The_words_on_a_lit_setting_hold_text_contrast(string tokens)
    {
        var file = TokenFile.Load(tokens);
        foreach (var ink in (string[])["Ink", "InkMuted", "InkSubtle"])
        {
            var ratio = file.Contrast(ink, "PrimarySoft");

            Assert.True(ratio >= 4.5, string.Create(CultureInfo.InvariantCulture, $"{tokens}: {ink} on PrimarySoft is {ratio:F2}:1"));
        }
    }

    private static Task OnSettings(Action<Window, SettingsViewModel> body) => OnSettings((window, settings) =>
    {
        body(window, settings);
        return Task.CompletedTask;
    });

    private static Task OnSettings(Func<Window, SettingsViewModel, Task> body) =>
        OnPage(new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { }), body);

    private static async Task OnPage(SettingsViewModel page, Func<Window, SettingsViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsLitTests).Assembly)
            .Dispatch(
                async () =>
                {
                    using var settings = page;
                    var window = new Window { Width = 1000, Height = 700, Content = new SettingsView { DataContext = settings } };
                    try
                    {
                        window.Show();
                        Settle(window);
                        await body(window, settings);
                    }
                    finally
                    {
                        window.Close();
                        Dispatcher.UIThread.RunJobs();
                    }

                    return true;
                },
                Token);

    private static void Search(Window window, string words)
    {
        Named<TextBox>(window, "SettingsFilterBox").Text = words;
        Settle(window);
    }

    private static void Enter(Window window)
    {
        Named<TextBox>(window, "SettingsFilterBox").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Settle(window);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static TextBlock Named(Window window, string name) => Named<TextBlock>(window, name);

    private static T Named<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));
}
