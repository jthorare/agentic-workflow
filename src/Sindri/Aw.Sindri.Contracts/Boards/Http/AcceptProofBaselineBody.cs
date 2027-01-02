namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Which new pictures a person accepts.</summary>
/// <param name="Head">The commit the person looked at.</param>
/// <param name="BaselineKey">One screen.</param>
/// <param name="AcceptAll">Or every screen that waits.</param>
public sealed record AcceptProofBaselineBody(string Head, string? BaselineKey = null, bool AcceptAll = false);
