using Aw.Kernel;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri wf diff &lt;slug&gt; --from &lt;n&gt; --to &lt;m&gt; [--json]' (#2977): a client of GET /sindri/workflows/{slug}/diff. It reads the route and never starts the control plane.
/// Exit 0 ok, 1 when Sindri isn't running, 2 on usage or any other error.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verb writes.</param>
internal sealed class WfDiffVerb(ControlPlaneClient client, Output output)
{
    internal const string Usage = "usage: sindri wf diff <slug> --from <n> --to <m> [--json]";

    internal Task<int> Run(string[] args, CancellationToken ct)
    {
        _ = (client, output, args, ct);
        throw new NotSupportedException("red: the stub");
    }
}
