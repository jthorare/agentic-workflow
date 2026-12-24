using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// The owner's answer to a lane's question, written back to aw-meta (issue 4918, Boards D12; 'aw-meta owner-answer'). The one aw-meta write Sindri makes, for a person or an agent session: any other
/// caller is refused with SND-AUTH-002 (<see cref="OwnerCaller.Refusal"/>) before the program runs, whatever the caller above this checked. The team comes from the decision's key and is checked again; the text is 1 to
/// <see cref="QuestionDelivery.AnswerMax"/> characters.
/// </summary>
/// <param name="program">Runs 'aw-meta owner-answer'.</param>
/// <param name="callers">Who writes.</param>
internal sealed class MetaQuestionWriteBack(IMetaOwnerAnswerer program, ICallerContextAccessor callers)
{
    /// <summary>Records <paramref name="text"/> as the answer to <paramref name="question"/>.</summary>
    /// <param name="question">The aw-meta question.</param>
    /// <param name="text">The answer.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Nothing on success; the refusal, or why aw-meta did not record it.</returns>
    internal async ValueTask<Result<Unit>> Answer(MetaQuestionRef question, string? text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (OwnerCaller.Refusal(callers, "answering an aw-meta owner question") is { } refused)
        {
            return refused;
        }

        if (MetaQueryRules.TeamProblem(question.Team) is { } team)
        {
            return SindriErrors.HomeActionRefused.With(team);
        }

        if (string.IsNullOrWhiteSpace(text) || text.Length > QuestionDelivery.AnswerMax || text.Any(static c => char.IsControl(c) && c is not ('\n' or '\t')))
        {
            return SindriErrors.HomeTextLength.With($"an answer is 1 to {QuestionDelivery.AnswerMax} characters with no control character (fix: write it in 'text')");
        }

        var recorded = await program.Answer(question.Team, question.Number, text, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : Unit.Value;
    }
}
