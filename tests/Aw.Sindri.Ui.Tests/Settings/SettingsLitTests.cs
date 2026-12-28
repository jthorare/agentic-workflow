using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Theme;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Parity row 76: the setting a search found lights up when Enter opens its section.</summary>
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
        settings.Filter = "theme";
        Settle(window);

        Assert.DoesNotContain("lit", Named(window, "ReduceMotionText").Classes);
    });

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

    private static async Task OnSettings(Action<Window, SettingsViewModel> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsLitTests).Assembly)
            .Dispatch(
                () =>
                {
                    using var settings = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { });
                    var window = new Window { Width = 1000, Height = 700, Content = new SettingsView { DataContext = settings } };
                    try
                    {
                        window.Show();
                        Settle(window);
                        body(window, settings);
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
