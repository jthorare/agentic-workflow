using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>All a switch needs to start the new agent, found before the old one is stopped (issue 5696).</summary>
/// <param name="Old">The old agent's launch.</param>
/// <param name="First">The new launch.</param>
/// <param name="Place">The work item it goes on with.</param>
/// <param name="Agent">The chosen agent.</param>
/// <param name="Brief">Its instructions.</param>
/// <param name="Handoff">Where the work stands, as data.</param>
internal sealed record CardSwitchPlan(LaunchRow Old, FirstStart First, FirstPlace Place, string Agent, string Brief, string Handoff);
