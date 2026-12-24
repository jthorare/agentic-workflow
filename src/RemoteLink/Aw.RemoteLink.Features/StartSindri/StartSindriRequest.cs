using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.StartSindri;

/// <summary>Starts Sindri on the computer and connects.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record StartSindriRequest(ComputerId ComputerId);
