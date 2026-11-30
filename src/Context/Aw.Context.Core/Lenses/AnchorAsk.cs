using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Walks;

namespace Aw.Context.Core.Lenses;

/// <summary>What <see cref="AnchorSet.Resolve"/> is asked (AW1006: at most 5 parameters): the names, how far each anchor's scope reaches, and the scrubber a refusal's text leaves through (#4196).</summary>
/// <param name="Given">The anchors as given: keys, aliases or labels.</param>
/// <param name="Depth">The cascade depth of each anchor's scope.</param>
/// <param name="Cascade">What the cascade may do; null for the default.</param>
/// <param name="Walk">How many anchors' walks may run at once.</param>
/// <param name="Scrub">The scrubber of a refusal's choice labels and detail.</param>
internal sealed record AnchorAsk(IReadOnlyList<string> Given, int Depth, CascadeOptions? Cascade, WalkOptions Walk, AnchorScrub Scrub);
