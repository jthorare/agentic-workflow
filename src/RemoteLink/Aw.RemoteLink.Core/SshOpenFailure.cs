namespace Aw.RemoteLink.Core;

/// <summary>A refused open.</summary>
/// <param name="Kind">Why.</param>
/// <param name="Text">What the library said, or null. Never a secret.</param>
/// <param name="Offered">The host key the computer showed, for <see cref="SshOpenFailureKind.HostKeyRejected"/>.</param>
public sealed record SshOpenFailure(SshOpenFailureKind Kind, string? Text = null, HostKeyOffer? Offered = null);
