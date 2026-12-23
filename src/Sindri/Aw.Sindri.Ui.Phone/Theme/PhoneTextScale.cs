using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Theme;

/// <summary>Sizes the phone app's text for what the person chose in the phone's Settings (Dynamic Type on iOS).</summary>
internal static class PhoneTextScale
{
    private const string Prefix = "Phone.Size.";

    private static readonly Dictionary<string, double> _sizes =
        new(StringComparer.Ordinal) { ["Large"] = 28, ["Heading"] = 22, ["Body"] = 17, ["Text"] = 16, ["Caption"] = 13.5, ["Tab"] = 11 };

    /// <summary>Puts the sizes in.</summary>
    /// <param name="resources">The app's resources.</param>
    /// <param name="scale">1 for the phone's default text size.</param>
    internal static void Apply(IResourceDictionary resources, double scale)
    {
        foreach (var (name, size) in _sizes)
        {
            resources[Prefix + name] = size * Math.Max(1, scale);
        }
    }
}
