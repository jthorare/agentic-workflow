namespace Aw.Sindri.Core.Evolve;

/// <summary>What one correction pass did.</summary>
/// <param name="Nominated">Corrections saved as new private proposals.</param>
/// <param name="Merged">Nominations merged into a proposal that already existed (more support, or a replay after a crash).</param>
/// <param name="Inspect">Corrections kept for private inspection.</param>
/// <param name="Contested">Live proposals parked as held because new evidence contradicts them.</param>
/// <param name="PreviouslyRejected">Nominations the owner had rejected before; nothing was written for them.</param>
/// <param name="Cursor">The cursor after the pass.</param>
internal sealed record CorrectionIngested(int Nominated, int Merged, int Inspect, int Contested, int PreviouslyRejected, long Cursor);
