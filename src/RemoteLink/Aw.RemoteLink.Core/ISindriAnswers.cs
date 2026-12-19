using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>Reads the two JSON answers of the computer's <c>sindri</c> command. Core holds no JSON context, so the Features project fills this port.</summary>
public interface ISindriAnswers
{
    /// <summary>Reads the answer of <c>sindri remote status --json</c>. The JSON is the last standard-output line that starts with a brace.</summary>
    /// <param name="stdout">What the command wrote.</param>
    /// <returns>The status, or the refusal.</returns>
    public Result<SindriStatus> ReadStatus(string stdout);

    /// <summary>Reads the pair code out of the answer of <c>sindri remote pair --json</c>.</summary>
    /// <param name="stdout">What the command wrote.</param>
    /// <returns>The code, or the refusal.</returns>
    public Result<PairCode> ReadPairCode(string stdout);
}
