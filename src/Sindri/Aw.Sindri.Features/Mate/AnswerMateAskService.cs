using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Mate;

/// <summary>Records the home Mate's or owner's answer to a card agent's question and wakes waiting callers (issue 6109).</summary>
internal sealed class AnswerMateAskService(MateAskGate gate, MateAskRights rights) : IService<AnswerMateAskRequest, MateAskView>
{
    private const int AnswerMax = 16_000;

    public async ValueTask<Result<MateAskView>> Handle(AnswerMateAskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (rights.CanAnswer() is not { IsSuccess: true, Value: var caller } c)
        {
            return c.Error;
        }

        if (!MateMessageId.TryFrom(request.Id, out var id))
        {
            return SindriErrors.InvalidInput.With("an ask id must be a lower-case UUID version 7");
        }

        if (rights.CleanText(request.Answer, AnswerMax, "answer") is not { IsSuccess: true, Value: var clean } t)
        {
            return t.Error;
        }

        await gate.WaitLock(cancellationToken).ConfigureAwait(false);
        try
        {
            return SaveAnswer(id, clean, caller.Actor);
        }
        finally
        {
            gate.ReleaseLock();
        }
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
