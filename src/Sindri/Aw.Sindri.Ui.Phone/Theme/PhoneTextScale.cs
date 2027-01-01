using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Theme;

/// <summary>Sizes the phone app's text for what the person chose in the phone's Settings (Dynamic Type on iOS).</summary>
internal static class PhoneTextScale
{
    private const string Prefix = "Phone.Size.";

    // why: five tabs share the closed phone's width, and past this "Needs You" takes two lines; iOS's own tab bar doesn't grow at all
    private const double TabMost = 1.3;

    // why: a large title has no use for more of the closed phone; TitleText fits a long word to the room, down to the smaller text's size
    private const double LargeMost = 2.4;

    // why: the banner and the terminal's row stand over a page that must stay usable; past this they would take half of the closed phone
    private const double NoticeMost = 2;

    // why: beside a terminal's buttons a name has about 110 points on the closed phone, which hold eight letters up to here
    private const double BesideMost = 1.25;

    // why: each point of the buttons' words is three off the name
    private const double BesideButtonMost = 1.45;

    // why: from 11 to 17, the sizes the terminal's text has anyway; larger letters would leave too few columns and lines
    private const double TerminalMost = 17d / 11;

    private static readonly Dictionary<string, double> _sizes = new(StringComparer.Ordinal)
    {
        ["Large"] = 28,
        ["Heading"] = 22,
        ["Body"] = 17,
        ["Text"] = 16,
        ["Caption"] = 13.5,
        ["Tab"] = 11,
        ["Beside"] = 17,
        ["BesideButton"] = 14,
        ["Banner"] = 13.5,
        ["BannerButton"] = 16,
        ["Notice"] = 14,
        ["Terminal"] = 11,
    };

    /// <summary>Puts the sizes in.</summary>
    /// <param name="resources">The app's resources.</param>
    /// <param name="scale">1 for the phone's default text size.</param>
    internal static void Apply(IResourceDictionary resources, double scale)
    {
        foreach (var (name, size) in _sizes)
        {
            var most = name switch
            {
                "Tab" => TabMost,
                "Large" => LargeMost,
                "Beside" => BesideMost,
                "BesideButton" => BesideButtonMost,
                "Banner" or "BannerButton" or "Notice" => NoticeMost,
                "Terminal" => TerminalMost,
                _ => double.MaxValue,
            };
            resources[Prefix + name] = size * Math.Clamp(scale, 1, most);
        }
    }
}
