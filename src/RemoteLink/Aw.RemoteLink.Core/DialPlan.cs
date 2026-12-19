namespace Aw.RemoteLink.Core;

/// <summary>What one dial may do.</summary>
/// <param name="SignIn">How to sign in.</param>
/// <param name="MayPair">True inside a person's tap (connect, pair again): the dial may ask about a host key and may pair. A reconnect never does either.</param>
/// <param name="ForcePair">True for pair again: pair even when a credential is stored, and replace it.</param>
/// <param name="AfterInstall">True for the sign-in right after the phone added its key: a refused key is then <see cref="LinkFailure.KeyRejectedAfterInstall"/>.</param>
/// <param name="Quiet">True for a reconnect: the state stays <c>Reconnecting</c> while the dial runs.</param>
internal sealed record DialPlan(SshSignIn SignIn, bool MayPair, bool ForcePair = false, bool AfterInstall = false, bool Quiet = false);
