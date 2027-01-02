using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>The column skills whose agents have not said how they ended, for the sweep that looks for idle agents.</summary>
public interface IUnreportedColumnSkills
{
    /// <summary>The skills that <paramref name="launches"/> are still to report. A card that is hands-off, off its board, out of the skill's column or already says that it waits for a person has none.</summary>
    /// <param name="launches">The launches to look for.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The skills, or why they can't be read now.</returns>
    public ValueTask<Result<IReadOnlyList<UnreportedColumnSkill>>> Of(IReadOnlyCollection<LaunchId> launches, CancellationToken cancellationToken);

    /// <summary>Says on the card and on Needs you that the skill's agent went idle without an outcome. Nothing is said when the skill has one by now or the card moved on.</summary>
    /// <param name="skill">The skill.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Whether the card was told.</returns>
    public ValueTask<Result<bool>> Silent(UnreportedColumnSkill skill, CancellationToken cancellationToken);
}
