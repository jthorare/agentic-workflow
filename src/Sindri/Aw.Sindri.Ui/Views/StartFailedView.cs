using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Views;

/// <summary>
/// What a head with one view shows when the app failed to start or stopped following (SND-UI-004): the sentence, the
/// code and the exception's type, never its message. A phone app can't end itself, so it must not stay blank. The title
/// takes the focus when the view comes up: a live region that arrives with its text may not be spoken.
/// </summary>
internal sealed class StartFailedView : UserControl
{
    /// <summary>The code the view shows.</summary>
    internal const string Code = "SND-UI-004";

    private readonly TextBlock _title = new() { Text = "Sindri couldn't start", TextWrapping = TextWrapping.Wrap, Focusable = true };

    /// <summary>The view for one failure.</summary>
    /// <param name="exceptionType">The exception's type name.</param>
    public StartFailedView(string exceptionType)
    {
        _title.Classes.Add("detail-title");
        var next = new TextBlock { Text = "Close the app and open it again.", TextWrapping = TextWrapping.Wrap };
        var code = new TextBlock { Text = $"{Code} ({exceptionType})", TextWrapping = TextWrapping.Wrap };
        code.Classes.Add("caption");
        code.Classes.Add("subtle");
        AutomationProperties.SetLiveSetting(_title, AutomationLiveSetting.Assertive);
        Content = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(24),
            MaxWidth = 480,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _title, next, code },
        };
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        _ = _title.Focus();
    }
}
