using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>How far down the first card of a list may start.</summary>
/// <param name="Within">The automation name or x:Name of the list.</param>
/// <param name="MaxTop">The largest top edge of its first card, in points from the top of the screen.</param>
/// <param name="Poses">The poses it holds for; both when null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IosFirstCard(string Within, double MaxTop, IReadOnlyList<IosPose>? Poses = null);
