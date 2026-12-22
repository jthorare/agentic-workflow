using Aw.Kernel;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// Writes the owner's answer to a lane's question back to aw-meta (Boards D12): 'aw-meta owner-answer q&lt;n&gt; --answer &lt;text&gt; --team &lt;team&gt;'. It is the one aw-meta write Sindri makes, and the
/// owner's alone: <see cref="Commands.OwnerCaller"/> checks the caller before it runs. It never runs merge-run, gate-run or lane-recycle.
/// </summary>
public interface IMetaOwnerAnswerer
{
    /// <summary>Records <paramref name="text"/> as the answer to question <paramref name="number"/> of <paramref name="team"/>; aw-meta then relays it to the lane.</summary>
    /// <param name="team">The team, already checked by <see cref="MetaQueryRules.TeamProblem"/>.</param>
    /// <param name="number">The question's number (q&lt;n&gt;), above 0.</param>
    /// <param name="text">The answer.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Aw-meta's own line about the relay, or why the answer was not recorded.</returns>
    public ValueTask<Result<string>> Answer(string team, int number, string text, CancellationToken cancellationToken);
}
