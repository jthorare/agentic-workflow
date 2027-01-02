using Aw.Evidence.Core.Geometry;

namespace Aw.Evidence.Core.Ios;

/// <summary>An element a person can see.</summary>
/// <param name="Node">The element.</param>
/// <param name="Seen">The part of it that no scrolling list hides. It may pass the right edge of the screen: that is a finding.</param>
/// <param name="InControl">True when it is part of a control.</param>
/// <param name="InList">True when it is in a part that scrolls: the rest of it is a swipe away.</param>
/// <param name="IsCut">True when a scrolling list shows only a part of it: then its size and its last row say nothing.</param>
internal sealed record PhoneShownNode(PhoneNode Node, Box Seen, bool InControl, bool InList, bool IsCut)
{
    /// <summary>True when it ends in the fade that the app draws over the foot of a list: its letters are pale there on purpose.</summary>
    internal bool InFade { get; init; }
}
