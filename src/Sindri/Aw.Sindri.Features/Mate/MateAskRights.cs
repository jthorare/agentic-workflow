using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Mate;

/// <summary>Rights and input checks for card-agent questions to the home Mate (issue 6109).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateAskRights(ICallerContextAccessor callers, IBoardCards cards, ICardLiveAgent live, ITextScrubber scrubber)
{
    internal Result<CallerContext> CanAsk() => callers.Current switch
    {
        null => SindriErrors.AuthRefused.With("asking the Mate needs a caller"),
        { IsMate: true } => SindriErrors.AuthRefused.With("the home Mate cannot ask itself"),
        { Class: CallerClass.Session, Launch: null } => SindriErrors.AuthRefused.With("only a card's launched agent session or the owner may ask the Mate"),
        { } caller => caller,
    };

    internal Result<CallerContext> CanRead() => callers.Current switch
    {
        null => SindriErrors.AuthRefused.With("reading a question to the Mate needs a caller"),
        { Class: CallerClass.Session, Launch: null } => SindriErrors.AuthRefused.With("an agent session without a launch cannot read Mate questions"),
        { } caller => caller,
    };

    internal Result<CallerContext> CanList() => callers.Current switch
    {
        { IsMate: true } caller => caller,
        { } caller when OwnerCaller.IsPerson(caller) => caller,
        _ => SindriErrors.AuthRefused.With("only the owner or the home Mate may list Mate questions"),
    };

    internal Result<CallerContext> CanAnswer() => callers.Current switch
    {
        { IsMate: true } caller => caller,
        { Class: CallerClass.Human } caller => caller,
        { Class: CallerClass.RemoteHuman, RemoteDevice: not null } caller => caller,
        _ => SindriErrors.AuthRefused.With("only the home Mate or the owner may answer a question to the Mate"),
    };

    internal async ValueTask<Result<BoardCardDetail>> OwnsCard(CallerContext caller, BoardCardId card, CancellationToken cancellationToken)
    {
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        if (caller.Class != CallerClass.Session)
        {
            return detail;
        }

        var owned = caller.Launch is { } launch ? await live.Has(detail, launch, cancellationToken).ConfigureAwait(false) : Results.Success(value: false);
        if (owned.IsError)
        {
            return owned.Error;
        }

        return owned.Value ? detail : SindriErrors.WakeNotYourCard.With($"Card {card.Value} is not this session's card; nothing was sent");
    }

    internal Result<string> CleanText(string? text, int max, string label) =>
        text?.Trim() is { Length: > 0 } t && t.Length <= max && !t.Any(static c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
            ? scrubber.Scrub(t)
            : SindriErrors.InvalidInput.With(string.Create(CultureInfo.InvariantCulture, $"{label} needs 1 to {max} characters without control characters"));
}
