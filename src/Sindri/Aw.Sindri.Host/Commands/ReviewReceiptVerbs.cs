using Aw.Kernel;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri review receipt write &lt;link&gt; [--json]' (stub: red commit).</summary>
#pragma warning disable CS9113 // red commit
internal sealed class ReviewReceiptVerbs(ControlPlaneClient client, Output output, Func<bool, CancellationToken, Task<Error?>> ensureRunning)
#pragma warning restore CS9113
{
    internal Task<int> Run(string[] args, CancellationToken ct) => throw new NotSupportedException();
}
