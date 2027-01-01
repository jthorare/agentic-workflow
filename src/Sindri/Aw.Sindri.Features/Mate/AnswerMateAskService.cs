using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Features.Mate;

/// <summary>Records the home Mate's or owner's answer to a card agent's question and wakes waiting callers (issue 6109).</summary>
[AwCommand]
internal sealed class AnswerMateAskService(MateAskGate gate, MateAskRights rights, IPhoneSends phones) : IService<AnswerMateAskRequest, MateAskView>
{
    private const int AnswerMax = 16_000;

    public async ValueTask<Result<MateAskView>> Handle(AnswerMateAskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = rights.CanAnswer();
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (!MateMessageId.TryFrom(request.Id, out var id))
        {
            return SindriErrors.InvalidInput.With("an ask id must be a lower-case UUID version 7");
        }

        var clean = rights.CleanText(request.Answer, AnswerMax, "answer");
        if (clean.IsError)
        {
            return clean.Error;
        }

        Result<MateAskView> result;
        bool waiting;
        await gate.WaitLock(cancellationToken).ConfigureAwait(false);
        try
        {
            waiting = gate.Find(id) is { Answer: null };
            result = SaveAnswer(id, clean.Value, caller.Value.Actor);
        }
        finally
        {
            gate.ReleaseLock();
        }

        if (waiting && result.IsSuccess)
        {
            await phones.TellWidgetRefresh(CancellationToken.None).ConfigureAwait(false);
        }

        return result;
    }

    private Result<MateAskView> SaveAnswer(MateMessageId id, string answer, string actor)
    {
        if (gate.Find(id) is not { } ask)
        {
            return SindriErrors.MateAskNotFound.With($"No question {id.Value}");
        }

        if (ask.Answer is not null)
        {
            return string.Equals(ask.Answer, answer, StringComparison.Ordinal) ? ask : SindriErrors.MateAskRefused.With("this question was already answered with another text");
        }

        var answered = ask with { Status = "answered", Answer = answer, AnsweredBy = actor, TimedOut = false };
        gate.Publish(answered);
        return answered;
    }
}
