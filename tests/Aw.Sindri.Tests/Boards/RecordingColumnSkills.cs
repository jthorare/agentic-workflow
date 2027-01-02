using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Tests.Boards;

// keeps what it was asked to send; an error set here is what the card's agent refused
internal sealed class RecordingColumnSkills : IColumnSkills
{
    internal List<ColumnSkill> Sent { get; } = [];

    internal Error? Refuses { get; set; }

    internal Action? OnSend { get; set; }

    public ValueTask<Result<ColumnSkillSent>> Send(ColumnSkill skill, CancellationToken cancellationToken)
    {
        if (Refuses is { } error)
        {
            return ValueTask.FromResult<Result<ColumnSkillSent>>(error);
        }

        OnSend?.Invoke();
        Sent.Add(skill);
        return ValueTask.FromResult<Result<ColumnSkillSent>>(new ColumnSkillSent("delivered", Launch: null));
    }
}
