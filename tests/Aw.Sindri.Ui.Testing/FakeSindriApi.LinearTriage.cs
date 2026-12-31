using System.Net;
using Aw.Kernel;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The Linear triage queue and on-call auto-triage routes of <see cref="FakeSindriApi"/> (#5249).</summary>
internal sealed partial class FakeSindriApi
{
    private const string DefaultTriageJson =
        """{"connected":true,"viewer":{"id":"usr-viewer","name":"Sam"},"writeEnabled":true,"feed":{"state":"ok","lastSyncedAt":null,"code":null,"reread":null},"onCall":{"enabled":false,"configured":true,"assigneeId":"usr-viewer","assigneeName":"Sam","bugLabelId":"lbl-bug","workflowSlug":"bug-to-pr","destinationSummary":"acme/api","lastBaselineAt":null},"items":[],"snoozedCount":0}""";

    private readonly List<(string Key, LinearTriageActBody Body)> _linearTriageActions = [];
    private readonly List<bool> _linearTriageOnCallChanges = [];

    /// <summary>GET /sindri/linear/triage's answer (connected empty queue by default).</summary>
    public RouteAnswer LinearTriageAnswer { get; set; } = new(HttpStatusCode.OK, DefaultTriageJson);

    /// <summary>POST /sindri/linear/triage/{key}/act's answer when set; null answers an applied result matching the request.</summary>
    public RouteAnswer? LinearTriageActAnswer { get; set; }

    /// <summary>POST /sindri/linear/triage/on-call's answer when set; null answers an updated on-call state matching the requested flag.</summary>
    public RouteAnswer? LinearTriageOnCallAnswer { get; set; }

    /// <summary>The triage actions sent by the UI, in order.</summary>
    public IReadOnlyList<(string Key, LinearTriageActBody Body)> LinearTriageActions
    {
        get { lock (_gate) { return [.. _linearTriageActions]; } }
    }

    /// <summary>The on-call enabled values sent by the UI, in order.</summary>
    public IReadOnlyList<bool> LinearTriageOnCallChanges
    {
        get { lock (_gate) { return [.. _linearTriageOnCallChanges]; } }
    }

    public Task<Result<LinearTriageQueue>> LinearTriage(Uri api, CancellationToken cancellationToken) =>
        Task.FromResult(Answer<LinearTriageQueue>(api, LinearRoutes.Triage, LinearTriageAnswer));

    public Task<Result<LinearTriageActResult>> ActLinearTriage(Uri api, string key, LinearTriageActBody body, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _linearTriageActions.Add((key, body));
        }

        if (LinearTriageActAnswer is { } configured)
        {
            return Task.FromResult(Answer<LinearTriageActResult>(api, LinearRoutes.TriageAct(key), configured));
        }

        var runId = string.Equals(body.Action, "accept_and_start", StringComparison.Ordinal) ? "bug-to-pr@1:1" : null;
        var workflowStatus = runId is not null ? "started" : null;
        var message = runId is not null
            ? $"Accepted {key} · started bug-to-pr ({runId})"
            : string.Equals(body.Action, "send_to_board", StringComparison.Ordinal)
                ? $"Added {key} to Triage board (To Do)"
                : $"Updated {key} ({body.Action})";
        var json = $$"""{"outcome":"applied","key":"{{key}}","action":"{{body.Action}}","clientId":"{{body.ClientId}}","syncedToLinear":true,"runId":{{(runId is null ? "null" : $"\"{runId}\"")}},"workflowStatus":{{(workflowStatus is null ? "null" : $"\"{workflowStatus}\"")}},"message":"{{message}}"}""";
        return Task.FromResult(Answer<LinearTriageActResult>(api, LinearRoutes.TriageAct(key), new RouteAnswer(HttpStatusCode.OK, json)));
    }

    public Task<Result<LinearTriageOnCallResult>> SetLinearTriageOnCall(Uri api, bool enabled, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _linearTriageOnCallChanges.Add(enabled);
        }

        if (LinearTriageOnCallAnswer is { } configured)
        {
            return Task.FromResult(Answer<LinearTriageOnCallResult>(api, LinearRoutes.TriageOnCall, configured));
        }

        var flag = enabled ? "true" : "false";
        var json = $$"""{"onCall":{"enabled":{{flag}},"configured":true,"assigneeId":"usr-viewer","assigneeName":"Sam","bugLabelId":"lbl-bug","workflowSlug":"bug-to-pr","destinationSummary":"acme/api","lastBaselineAt":"2026-12-18T00:00:00Z"},"changed":true,"baselined":{{flag}}}""";
        return Task.FromResult(Answer<LinearTriageOnCallResult>(api, LinearRoutes.TriageOnCall, new RouteAnswer(HttpStatusCode.OK, json)));
    }
}
