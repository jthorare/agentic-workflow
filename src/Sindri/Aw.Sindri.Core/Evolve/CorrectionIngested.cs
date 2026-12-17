namespace Aw.Sindri.Core.Evolve;

/// <summary>What one correction pass did.</summary>
/// <param name="Nominated">Corrections saved or merged as private proposals.</param>
/// <param name="Inspect">Corrections kept for private inspection.</param>
/// <param name="PreviouslyRejected">Nominations the owner had rejected before; nothing was written for them.</param>
/// <param name="Cursor">The cursor after the pass.</param>
internal sealed record CorrectionIngested(int Nominated, int Inspect, int PreviouslyRejected, long Cursor);
