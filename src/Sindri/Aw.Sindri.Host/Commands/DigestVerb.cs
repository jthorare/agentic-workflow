using Aw.Kernel;
using Aw.Sindri.Features.GetDigest;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri digest [--json] [--fence|--no-fence]' (issue 5255).</summary>
internal sealed class DigestVerb
{
    internal DigestVerb(ControlPlaneClient client, Output output, Func<CancellationToken, Task<Error?>>? ensureRunning = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(output);
        _ = ensureRunning;
    }

    internal Task<int> Run(string[] args, CancellationToken ct) => throw new NotSupportedException(nameof(DigestVerb));

    internal static (bool Json, bool? Fence)? Parse(string[] words) => throw new NotSupportedException();

    internal static string Text(GetDigestResponse digest, bool fence) => throw new NotSupportedException();
}
