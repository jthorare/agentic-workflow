using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>
/// The member 'kept' of a wake's refusal (issue 6030, seam 1): true when the card's queue holds a message with the request's id, false when none
/// was taken. SND-WAKE-004 also has 'generation', the seat's number now. A refusal from before the lookup of the id (a bad request, SND-WAKE-007, SND-WAKE-012, a 503) has no such member.
/// </summary>
internal static class WakeKept
{
    private const string Name = "kept";

    private static readonly JsonElement _yes = Value("true");
    private static readonly JsonElement _no = Value("false");

    /// <summary>The refusal with 'kept', for a refusal that came after the lookup of the request id.</summary>
    internal static Error On(Error refusal, bool kept) => refusal.WithExtension(Name, kept ? _yes : _no);

    /// <summary>SND-WAKE-004 with the seat's number as it is now.</summary>
    internal static Error SeatChanged(long now)
    {
        var number = now.ToString(CultureInfo.InvariantCulture);
        return SindriErrors.WakeSeatChanged.With($"The card's seat changed since you looked: its number is {number} now. Nothing was sent (fix: read the card again)").WithExtension("generation", Value(number));
    }

    /// <summary>What a refusal from under the card's lock says: only SND-WAKE-001 stores the message first.</summary>
    internal static Result<WakeCardAgentResponse> Marked(Result<WakeCardAgentResponse> answer, bool hasText)
    {
        // why: 'not built yet' has the kind of an outage, and it is a refusal of this message all the same: it says that nothing was kept
        var outage = answer.IsError && answer.Error.Kind == ErrorKind.Unavailable && !Is(answer.Error, SindriErrors.WakeNotBuilt);
        if (!answer.IsError || outage || Is(answer.Error, SindriErrors.WakeNotYourCard))
        {
            return answer;
        }

        return On(answer.Error, hasText && Is(answer.Error, SindriErrors.WakeAgentUnreachable));
    }

    private static bool Is(Error refusal, ErrorDefinition code) => string.Equals(refusal.Code, code.Code, StringComparison.Ordinal);

    private static JsonElement Value(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        return parsed.RootElement.Clone();
    }
}
