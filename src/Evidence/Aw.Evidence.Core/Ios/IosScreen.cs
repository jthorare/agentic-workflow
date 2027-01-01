using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>One screen of the phone app.</summary>
/// <param name="Name">The app's own name of the screen (a PhoneFixtures key); it also names the frame files.</param>
/// <param name="FirstCard">Where the first card of a list must start, when the screen has such a list.</param>
/// <param name="Poses">The poses it is captured in; both when null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IosScreen(string Name, IosFirstCard? FirstCard = null, IReadOnlyList<IosPose>? Poses = null);
