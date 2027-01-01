namespace Aw.Evidence.Core.Ios;

/// <summary>An element a person can see.</summary>
/// <param name="Node">The element.</param>
/// <param name="IsCut">True when a scrolling list shows only a part of it: then its size and its last row say nothing.</param>
internal sealed record PhoneShownNode(PhoneNode Node, bool IsCut);
