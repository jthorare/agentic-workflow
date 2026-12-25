using Aw.Kernel;

namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>What was already told, kept over a restart (port).</summary>
public interface IWaitingMarks
{
    /// <summary>Marks each of <paramref name="marks"/> as told.</summary>
    /// <param name="marks">The marks of the rows that are due.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The marks that weren't told before; each is kept before this returns.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> Claim(IReadOnlyList<string> marks, CancellationToken cancellationToken);
}
