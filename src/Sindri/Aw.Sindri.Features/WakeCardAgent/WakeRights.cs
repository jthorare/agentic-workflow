using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>What a caller may ask of a wake (issue 6030; docs/teams/linux/seams.md section 1). The caller decides, never the 'source' field.</summary>
internal sealed class WakeRights(ICallerContextAccessor callers, IViewReader views)
{
    /// <summary>The caller, or SND-WAKE-012 when somebody who is no person speaks as one or asks for what only a person may.</summary>
    internal Result<WakeSpeaker> Speaker(WakeCardAgentRequest request)
    {
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("a wake needs a caller");
        }

        var person = WakeSpeaker.IsPerson(caller);
        return !person && (WakeSpeaker.IsPersonWord(request.Source) || PersonOnly(request))
            ? SindriErrors.WakeOwnerOnly.With("Only the owner or the paired phone may send 'source' owner or phone, 'when' now or interrupt, or another provider, model or effort; nothing was sent (fix: send 'source' mate or workflow and leave the others out)")
            : new WakeSpeaker(caller, person);
    }

    /// <summary>SND-WAKE-007 for an agent session that names a card that is not its own: one that links its session, or whose run started it.</summary>
    internal async ValueTask<Result<Unit>> Own(CallerContext caller, BoardCardDetail detail, CancellationToken cancellationToken)
    {
        if (caller.Class != CallerClass.Session)
        {
            return Unit.Value;
        }

        var mine = caller.Launch is { } launch ? await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false) : Results.Success<LaunchRow?>(value: null);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (mine.IsError || runs.IsError)
        {
            return mine.IsError ? mine.Error : runs.Error;
        }

        return mine.Value is { } row && (Linked(detail, row) || runs.Value.Of(detail.Card.Id.Value).Any(r => string.Equals(r.Id.Value, row.Step.Run, StringComparison.Ordinal)))
            ? Unit.Value
            : SindriErrors.WakeNotYourCard.With($"Card {detail.Card.Id.Value} is not this session's card: it links no session of yours and none of its runs started you; nothing was sent");
    }

    private static bool PersonOnly(WakeCardAgentRequest request) =>
        request.When is "now" or "interrupt" || request.Provider is not null || request.Model is not null || request.Effort is not null;

    private static bool Linked(BoardCardDetail detail, LaunchRow launch) =>
        CardSessionLinks.Names(launch, detail.Links.Where(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase))
            .Select(static l => CardSessionLinks.Id(l.Reference)).ToHashSet(StringComparer.Ordinal));
}
