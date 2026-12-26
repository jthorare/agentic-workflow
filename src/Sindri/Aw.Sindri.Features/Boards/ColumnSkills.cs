using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Sends a column's skill line to the card's agent (issue 6782).</summary>
internal sealed class ColumnSkills : IColumnSkills
{
    public ValueTask<Result<ColumnSkillSent>> Send(ColumnSkill skill, CancellationToken cancellationToken) => throw new NotSupportedException();
}
