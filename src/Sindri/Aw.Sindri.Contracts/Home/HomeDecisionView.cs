namespace Aw.Sindri.Contracts.Home;

/// <summary>What a decision row asks for (issue 5250). The server also sends the decision's key and facts, which the page does not read.</summary>
/// <param name="Surfaces">Every place that asks for it.</param>
/// <param name="Urgency">'blocking', 'waiting' or 'later'.</param>
/// <param name="NextAction">What the owner does next, in words ('Answer the question').</param>
/// <param name="Project">The project it belongs to, or null when no source knows one.</param>
/// <param name="Card">The board card it belongs to ('card:&lt;card id&gt;'), or null. The app has no card page yet, so the row shows no link.</param>
public sealed record HomeDecisionView(IReadOnlyList<HomeSurfaceView> Surfaces, string Urgency, string NextAction, string? Project = null, string? Card = null);
