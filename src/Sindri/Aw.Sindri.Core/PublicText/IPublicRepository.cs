using Aw.Kernel;

namespace Aw.Sindri.Core.PublicText;

/// <summary>The clone of this public repo (port): what main already publishes.</summary>
public interface IPublicRepository
{
    /// <summary>Reads every text line and file name of main.</summary>
    /// <param name="directory">A directory inside the clone.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The corpus, or SND-PUBLIC-001 when the directory is no clone of this public repo with a main.</returns>
    public ValueTask<Result<PublicCorpus>> Main(string directory, CancellationToken cancellationToken);
}
