using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.PairAgain;

/// <summary>Pairs again after the computer ended this phone's access.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record PairAgainRequest(ComputerId ComputerId);
