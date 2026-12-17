using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.WriteSelfHealDraft;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri self-heal draft [--json]' (Boards spec PR 9 item 3, Tier 2): the failure Tier-1 self-heal (scripts/sindri-self-heal.sh)
/// could not fix comes in on standard input and goes to a scrubbed local draft. Local: it needs no control plane and posts nothing.
/// </summary>
/// <param name="services">The CLI's scoped services.</param>
/// <param name="output">Where answers go.</param>
/// <param name="stdin">Standard input.</param>
internal sealed class SelfHealCommand(IServiceProvider services, Output output, TextReader stdin)
{
    internal const string Usage = "self-heal draft [--json]";

    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (args is not (["draft"] or ["draft", "--json"]))
        {
            return await output.Error(SindriErrors.UnknownVerb.With($"'self-heal {string.Join(' ', args)}' is not a self-heal command: {Usage}")).ConfigureAwait(false);
        }

        var request = new WriteSelfHealDraftRequest(await stdin.ReadToEndAsync(ct).ConfigureAwait(false));
        var done = await services.GetRequiredService<IService<WriteSelfHealDraftRequest, WriteSelfHealDraftResponse>>().Handle(request, ct).ConfigureAwait(false);
        if (done.IsError)
        {
            return await output.Error(done.Error).ConfigureAwait(false);
        }

        return args is [_, "--json"] ? await output.Json(done.Value, 0).ConfigureAwait(false) : await output.Text(Line(done.Value), 0).ConfigureAwait(false);
    }

    private static string Line(WriteSelfHealDraftResponse done) => done switch
    {
        { Refusal: { } code } => $"no draft: {code} is an expected refusal, not a fault\n",
        { Created: true } => $"draft written: {done.Path}\n",
        _ => $"draft already there: {done.Path}\n",
    };
}
