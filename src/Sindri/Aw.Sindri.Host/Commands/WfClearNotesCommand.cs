using System.Globalization;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Workflows.Http;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core;
using NeedsYouKind = Aw.Sindri.Contracts.Home.Http.NeedsYouKind;
using ShownNotice = Aw.Sindri.Contracts.Notices.ShownNotice;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri wf clear-notes [--json]': clears the workflow notes on Needs you now, in one request. Questions and failed runs stay. Exit 0 ok, 1 not running, 2 refused.</summary>
internal static class WfClearNotesCommand
{
    private const string Usage = "usage: sindri wf clear-notes [--json]";

    internal static async Task<int> Run(string[] args, WorkflowDesk desk, Output output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        var json = args.Contains("--json", StringComparer.Ordinal);
        if (args.Any(static a => a != "--json"))
        {
            return await output.Error(SindriErrors.InvalidInput.With($"wf clear-notes takes no argument ({Usage})")).ConfigureAwait(false);
        }

        if (await desk.EnsureRunning(ct).ConfigureAwait(false) is { } down)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var list = await desk.Client.Get<GetNeedsYouResponse>(SindriRoutes.NeedsYouNeedsYou, ct).ConfigureAwait(false);
        if (list.IsError)
        {
            return await output.Error(list.Error).ConfigureAwait(false);
        }

        var shown = list.Value.Value.Rows.Where(static r => r.Kind == NeedsYouKind.WorkflowNotify).Select(static r => new ShownNotice(r.Id.Value, r.Since)).ToList();
        var cleared = await desk.Client.Post<ClearNoticesRequest, ClearNoticesResponse>(SindriRoutes.NeedsYouNoticesClear, new ClearNoticesRequest(shown), ct).ConfigureAwait(false);
        if (cleared.IsError)
        {
            return await output.Error(cleared.Error).ConfigureAwait(false);
        }

        return json
            ? await output.Raw(cleared.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(string.Create(CultureInfo.InvariantCulture, $"{cleared.Value.Value.Cleared} notes cleared\n"), 0).ConfigureAwait(false);
    }
}
