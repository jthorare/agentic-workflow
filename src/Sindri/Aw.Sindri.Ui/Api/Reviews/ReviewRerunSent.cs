namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>What the press did.</summary>
/// <param name="Rerun">The failed checks GitHub took.</param>
/// <param name="Unsure">True when GitHub did not answer.</param>
/// <param name="Refused">The failed checks GitHub did not take, when it took others.</param>
internal sealed record ReviewRerunSent(int Rerun, bool Unsure = false, IReadOnlyList<ReviewRefusedCheck>? Refused = null);
