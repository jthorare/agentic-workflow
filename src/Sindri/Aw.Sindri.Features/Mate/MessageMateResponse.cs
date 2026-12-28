using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Mate;

/// <summary>What became of a message to the Mate.</summary>
/// <param name="Id">The sender's id.</param>
/// <param name="Outcome">'delivered' (it left the input box), 'sent' (typed, and the box could not be read back) or 'uncertain' (it may have arrived; it is never typed again).</param>
internal sealed record MessageMateResponse(MateMessageId Id, string Outcome);
