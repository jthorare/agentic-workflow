using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;

namespace Aw.Context.Core.Map;

/// <summary>What <see cref="LensBasisReader.For"/> builds a basis from; the scrubber is required so no basis leaves without one (#4669).</summary>
/// <param name="Map">The map the caller may read.</param>
/// <param name="Settings">The checked settings.</param>
/// <param name="Scope">The profile's repos and the caller.</param>
/// <param name="Draft">True when the draft was read.</param>
/// <param name="Scrub">The scrubber the answer's anchor refusals leave through.</param>
public sealed record BasisAsk(VisibleMap Map, ContextSettings Settings, ContextScope Scope, bool Draft, AnchorScrub Scrub);
