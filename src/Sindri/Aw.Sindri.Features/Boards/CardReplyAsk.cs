using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A reply that could wait for the launch's agent.</summary>
internal sealed record CardReplyAsk(LaunchId Launch, ReplyToCardRequest Request, string Caller, string Fingerprint, string? Provider = null);
