using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>One screen of the phone app.</summary>
/// <param name="Name">The name of the frame files; also the app's own name of the screen (a PhoneFixtures key) unless <paramref name="Shows"/> gives it.</param>
/// <param name="FirstCard">Where the first card of a list must start, when the screen has such a list.</param>
/// <param name="Poses">The poses it is captured in; both when null.</param>
/// <param name="Looks">The looks it is captured in; light with the phone's own text size when null.</param>
/// <param name="Shows">The app's own name of the screen, for an entry that captures a screen another entry already has.</param>
/// <param name="Keyboard">The automation name of the text box that has the focus, with the keyboard up; no keyboard when null.</param>
/// <param name="Fold">What the running app must keep while the phone is opened and closed; the app starts in each pose when null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IosScreen(
    string Name,
    IosFirstCard? FirstCard = null,
    IReadOnlyList<IosPose>? Poses = null,
    IReadOnlyList<IosLook>? Looks = null,
    string? Shows = null,
    string? Keyboard = null,
    IosFold? Fold = null)
{
    /// <summary>The looks an entry without any is captured in.</summary>
    private static readonly IReadOnlyList<IosLook> _plain = [IosLook.Light];

    /// <summary>The app's own name of the screen.</summary>
    [JsonIgnore]
    public string Fixture => Shows ?? Name;

    /// <summary>The looks it is captured in.</summary>
    [JsonIgnore]
    public IReadOnlyList<IosLook> TakenIn => Looks ?? _plain;
}
