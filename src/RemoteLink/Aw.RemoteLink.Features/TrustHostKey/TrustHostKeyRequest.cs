using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.TrustHostKey;

/// <summary>Answers the host key question with yes.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record TrustHostKeyRequest(ComputerId ComputerId);
