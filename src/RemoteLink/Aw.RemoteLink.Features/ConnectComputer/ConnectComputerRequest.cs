using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.ConnectComputer;

/// <summary>Connects to a computer: what the person typed.</summary>
/// <param name="Computer">The computer.</param>
public sealed record ConnectComputerRequest(Computer Computer);
