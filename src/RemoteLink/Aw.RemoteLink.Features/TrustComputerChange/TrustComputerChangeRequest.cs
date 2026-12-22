using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.TrustComputerChange;

/// <summary>Accepts another Sindri behind the computer, after the link failed with ComputerChanged. The old credential is forgotten.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record TrustComputerChangeRequest(ComputerId ComputerId);
