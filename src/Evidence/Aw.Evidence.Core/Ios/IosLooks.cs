namespace Aw.Evidence.Core.Ios;

/// <summary>The names of the looks.</summary>
public static class IosLooks
{
    /// <summary>Every look, in capture order.</summary>
    public static IReadOnlyList<IosLook> All { get; } = [IosLook.Light, IosLook.LightLarge, IosLook.Dark, IosLook.DarkLarge];

    /// <summary>The look's name, as the manifest, the command line and the capture program write it.</summary>
    /// <param name="look">The look.</param>
    /// <returns>'light', 'light-large', 'dark' or 'dark-large'.</returns>
    public static string NameOf(IosLook look) => look switch
    {
        IosLook.Light => "light",
        IosLook.LightLarge => "light-large",
        IosLook.Dark => "dark",
        IosLook.DarkLarge => "dark-large",
        _ => throw new ArgumentOutOfRangeException(nameof(look), look, "no such look"),
    };

    /// <summary>What a frame's name ends with: nothing for the plain look.</summary>
    /// <param name="look">The look.</param>
    /// <param name="separator">What stands between the name and the look.</param>
    /// <returns>The separator and the look's name, or nothing.</returns>
    public static string SuffixOf(IosLook look, string separator) => look == IosLook.Light ? "" : separator + NameOf(look);

    /// <summary>Reads the --looks value.</summary>
    /// <param name="text">Names separated by commas; null for every look.</param>
    /// <returns>The looks in capture order, or null when a name is unknown or none is given.</returns>
    public static IReadOnlyList<IosLook>? Parse(string? text) => NamedList.Parse(text, All, NameOf);
}
