using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.RemoveKeyFromComputer;

/// <summary>Removes the phone's key line from the computer.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record RemoveKeyFromComputerRequest(ComputerId ComputerId);
