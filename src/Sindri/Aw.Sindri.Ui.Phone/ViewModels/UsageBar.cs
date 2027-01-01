namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One window of one provider as the tab shows it.</summary>
/// <param name="Label">The window's name.</param>
/// <param name="Used">The share used, in whole percent, or null when there is no current figure and no bar is drawn.</param>
/// <param name="Text">The line under it.</param>
internal sealed record UsageBar(string Label, double? Used, string Text)
{
    private const double High = 75;
    private const double Out = 90;

    /// <summary>Gets the share as it stands at the row's end, or null with no figure.</summary>
    public string? Share => Used is { } used ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{used:0}%") : null;

    /// <summary>Gets the bar's colour: a warning from 75% on, an error from 90% on.</summary>
    public PhoneTone Tone => Used switch
    {
        >= Out => PhoneTone.Error,
        >= High => PhoneTone.Warning,
        _ => PhoneTone.Primary,
    };
}
