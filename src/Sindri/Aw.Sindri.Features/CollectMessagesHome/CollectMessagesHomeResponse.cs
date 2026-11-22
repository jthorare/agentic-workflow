namespace Aw.Sindri.Features.CollectMessagesHome;

/// <summary>What a collector pass did.</summary>
/// <param name="Raised">How many rows it raised (a new episode each).</param>
/// <param name="Cleared">How many rows it cleared because their thread left Needs reply.</param>
/// <param name="Tray">The Messages part of the tray count: the open `dm` and `mention` rows after the pass (Home spec §6.3).</param>
internal sealed record CollectMessagesHomeResponse(int Raised, int Cleared, int Tray);
