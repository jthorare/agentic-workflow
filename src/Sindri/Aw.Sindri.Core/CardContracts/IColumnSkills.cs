using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Sends a column's skill to its card's agent. Only Sindri calls it, in process: there is no HTTP, MCP or command line form.</summary>
public interface IColumnSkills
{
    /// <summary>
    /// Types '/skill value' into the card's agent at the end of its turn, resuming or starting the agent when none runs. One event key sends once.
    /// Refuses a skill the agent doesn't have (SND-WAKE-018), a missing or malformed value (SND-WAKE-019) and what the card's queue refuses; a
    /// refusal uses up no event key.
    /// </summary>
    /// <param name="skill">The skill.</param>
    /// <param name="cancellationToken">Cancels the reads; a line that is being typed is typed to its end.</param>
    /// <returns>What became of it.</returns>
    public ValueTask<Result<ColumnSkillSent>> Send(ColumnSkill skill, CancellationToken cancellationToken);
}
