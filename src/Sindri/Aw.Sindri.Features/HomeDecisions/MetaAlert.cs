using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>One health alert that aw-meta's event log holds open: what the owner or the meta lane acts on.</summary>
/// <param name="Id">The stable id inside the team: 'lane-down:&lt;lane&gt;' or 'problem:&lt;session&gt;:&lt;key&gt;'.</param>
/// <param name="Text">The alert in words, not yet scrubbed.</param>
/// <param name="Who">The lane or session it is about.</param>
/// <param name="Why">The short reason chip.</param>
/// <param name="EventId">The event that opened it: the alert's version.</param>
/// <param name="At">When that event happened.</param>
/// <param name="Channel">The queue it belongs to: a lane that is down is routine coordination (the minion queue); an escalated problem is the owner's.</param>
internal sealed record MetaAlert(string Id, string Text, string Who, string Why, long EventId, DateTimeOffset At, HomeChannel Channel);
