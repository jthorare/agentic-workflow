using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Aw.Sindri.Ui.Phone.Views;
using Aw.UiDriver.Avalonia;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>What only a Debug build has: the UI driver (AW_UI_DRIVER=1) and one screen with made-up data (AW_PHONE_FIXTURE).</summary>
internal static class DebugStart
{
    private const string Variable = "AW_PHONE_FIXTURE";

    internal static AppBuilder Customize(AppBuilder builder) => builder.UseAwUiDriver([]);

    /// <summary>Shows the named screen in place of the app. A name that no screen has leaves the app as it is.</summary>
    internal static void Show(Application? app)
    {
        if (Environment.GetEnvironmentVariable(Variable) is { } name && PhoneFixtures.Has(name) && app?.ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            var view = new PhoneView();
            view.Slot.Content = PhoneFixtures.Make(name);
            // ios-capture.sh waits for this id, so a name that no screen has fails there and isn't pictured as the app's first page
            AutomationProperties.SetAutomationId(view, name);
            // why: a caret that blinks makes two pictures of one screen differ
            app.Styles.Add(new Style(static s => s.OfType<TextBox>()) { Setters = { new Setter(TextBox.CaretBlinkIntervalProperty, TimeSpan.Zero) } });
            single.MainView = view;
        }
    }
}
