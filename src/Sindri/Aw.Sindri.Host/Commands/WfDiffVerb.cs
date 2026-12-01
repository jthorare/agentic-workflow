using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Features.DiffWorkflow;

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

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var read = Read(args);
        if (read.IsError)
        {
            return await output.Error(read.Error).ConfigureAwait(false);
        }

        var (slug, from, to) = read.Value;
        // why: the route checks the two numbers, so a bad one gets the same SND-CLI-003 over HTTP, MCP and here
        var answer = await client.Get<DiffWorkflowResponse>("/sindri/workflows/" + Uri.EscapeDataString(slug) + UrlQuery.Of([("from", from), ("to", to)]), ct).ConfigureAwait(false);
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        return args.Contains("--json", StringComparer.Ordinal)
            ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(WfDiffText.Of(answer.Value.Value), 0).ConfigureAwait(false);
    }

    // one slug, '--from <n>' and '--to <m>' in any order, and the optional '--json'; anything else is usage
    private static Result<(string Slug, string From, string To)> Read(string[] args)
    {
        string? from = null;
        string? to = null;
        var slugs = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--json", StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(arg, "--from", StringComparison.Ordinal) || string.Equals(arg, "--to", StringComparison.Ordinal))
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                {
                    return SindriErrors.InvalidInput.With($"'{arg}' needs a revision number ({Usage})");
                }

                if (string.Equals(arg, "--from", StringComparison.Ordinal))
                {
                    from = args[++i];
                }
                else
                {
                    to = args[++i];
                }
            }
            else if (arg.StartsWith('-'))
            {
                return SindriErrors.InvalidInput.With($"'{arg}' isn't an option of wf diff ({Usage})");
            }
            else
            {
                slugs.Add(arg);
            }
        }

        return slugs.Count == 1 && from is not null && to is not null
            ? (slugs[0], from, to)
            : SindriErrors.InvalidInput.With($"wf diff takes one slug, --from and --to ({Usage})");
    }
}
