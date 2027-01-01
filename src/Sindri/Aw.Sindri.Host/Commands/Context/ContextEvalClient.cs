using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Host.Commands.Context;

/// <summary>The two HTTP reads used by context eval. Probes are scored locally.</summary>
internal sealed class ContextEvalClient(ControlPlaneClient client, Output output)
{
    internal static Task<Result<ApiAnswer<ContextResult>>> Ask(ControlPlaneClient api, string question, CancellationToken ct) =>
        api.Get<ContextResult>("/sindri/context/query?q=" + Uri.EscapeDataString(question), ct);

    internal async Task<int> Map(bool json, CancellationToken ct)
    {
        var run = await client.Get<MapQualityRun>("/sindri/context/eval/map", ct).ConfigureAwait(false);
        if (run.IsError)
        {
            var code = await output.Error(run.Error).ConfigureAwait(false);
            return ContextApiErrors.Attention.Contains(run.Error.Code) ? 1 : code;
        }

        return json ? await output.Raw(run.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(Map(run.Value.Value), 0).ConfigureAwait(false);
    }

    /// <summary>The map's quality as text.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The text.</returns>
    private static string Map(MapQualityRun run)
    {
        var r = run.Report;
        var text = new StringBuilder(Invariant($"map {r.MapVersion} quality\n"));
        var precision = Invariant($"  node precision {Show(r.NodePrecision)} (deterministic {Show(r.NodePrecisionDeterministic)}");
        _ = text.Append(precision).AppendLine(Invariant($", model {Show(r.NodePrecisionModel)}) · {r.Undecided} undecided"));
        _ = text.AppendLine(Invariant($"  link precision {Show(r.LinkPrecision)}"));
        _ = text.AppendLine(Invariant($"  unmapped rate {Show(r.UnmappedRate)}{(r.Window is null ? string.Empty : " over " + r.Window)}"));
        foreach (var bar in r.Bars)
        {
            _ = text.Append("  ").AppendLine(bar);
        }

        return text.Append("report ").AppendLine(run.Path).ToString();
    }

    private static string Show(Ratio ratio) => ratio.Value is { } v ? Invariant($"{v:0.00} ({ratio.Hits}/{ratio.Total})") : "not measured";

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
