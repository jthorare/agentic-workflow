namespace Aw.RemoteLink.Core;

/// <summary>The ports a link runs on.</summary>
/// <param name="Transport">The ssh client.</param>
/// <param name="Http">The HTTP calls through the forward.</param>
/// <param name="Secrets">The phone's store.</param>
/// <param name="Keys">The phone's key.</param>
/// <param name="Answers">The reader of the computer's JSON answers.</param>
public sealed record LinkPorts(ISshTransport Transport, ILinkHttp Http, ILinkSecrets Secrets, ILinkKeys Keys, ISindriAnswers Answers);
