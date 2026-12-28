using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.InstallKey;

/// <summary>Adds the phone's key on the computer, signing in with the password once.</summary>
/// <param name="ComputerId">The computer.</param>
/// <param name="Password">The computer's password. Used once, never stored.</param>
public sealed record InstallKeyRequest(ComputerId ComputerId, LinkPassword Password);
