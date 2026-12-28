using Aw.RemoteLink.Core;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>What the link to a host runs on.</summary>
/// <param name="Transport">This machine's ssh program.</param>
/// <param name="Http">The HTTP calls through the tunnel.</param>
/// <param name="Keys">The keys, which are ssh's own.</param>
/// <param name="Answers">Reads what the host's Sindri prints.</param>
internal sealed record LinkPieces(ISshTransport Transport, ILinkHttp Http, ILinkKeys Keys, ISindriAnswers Answers);
