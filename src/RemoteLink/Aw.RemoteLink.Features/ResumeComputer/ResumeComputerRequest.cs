using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.ResumeComputer;

/// <summary>Tells the link the app is back in the foreground.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record ResumeComputerRequest(ComputerId ComputerId);
