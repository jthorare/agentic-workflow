using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>
/// Runs a ready action of a Home Needs-you row that is not a decision or approve-all: a service pause, resume or run, a lost agent's bring back, or the dismiss of a workflow's note.
/// One send per action, once per press, never retried; an action it has no send for says so (<see cref="DispatchOutcome.Unhandled"/>).
/// </summary>
internal sealed class NeedsYouDispatcher
{
    private const string ServiceKind = "service";
    private const string PauseAction = "PauseService";
    private const string ResumeServiceAction = "ResumeService";
    private const string RunAction = "RunService";

    /// <summary>The catalog action that marks a workflow run seen; on a note it is Dismiss.</summary>
    internal const string SeenAction = "MarkWorkflowRunSeen";

    /// <summary>The catalog action that brings a lost agent back (issue 6385).</summary>
    internal const string ReviveAction = "ReviveSession";

    private const string AgentBackPrefix = "agent-back:";

    private readonly ISindriApi _api;
    private readonly Func<Uri?> _apiUrl;
    private readonly HashSet<string> _services = new(StringComparer.Ordinal);
    private readonly HashSet<string> _launches = new(StringComparer.Ordinal);
    private readonly HashSet<string> _runs = new(StringComparer.Ordinal);

    internal NeedsYouDispatcher(ISindriApi api, Func<Uri?> apiUrl)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(apiUrl);
        (_api, _apiUrl) = (api, apiUrl);
    }

    /// <summary>Runs the action on the row.</summary>
    /// <param name="entry">The row.</param>
    /// <param name="action">One of its ready actions.</param>
    /// <returns>What became of it.</returns>
    internal Task<NeedsYouDispatch> Run(NeedsYouEntry entry, NeedsYouAction action)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(action);
        var id = action.CatalogId;
        if (SubjectOf(entry, ServiceKind) is { } service && (string.Equals(id, PauseAction, StringComparison.Ordinal) || string.Equals(id, ResumeServiceAction, StringComparison.Ordinal) || string.Equals(id, RunAction, StringComparison.Ordinal)))
        {
            return Service(id, service);
        }

        if (string.Equals(id, SeenAction, StringComparison.Ordinal) && RunOf(entry) is { } run)
        {
            return Seen(run, action.Cli);
        }

        if (string.Equals(id, ReviveAction, StringComparison.Ordinal) && entry.Id.StartsWith(AgentBackPrefix, StringComparison.Ordinal))
        {
            return Revive(entry.Id[AgentBackPrefix.Length..], action.Cli);
        }

        return Task.FromResult(new NeedsYouDispatch(DispatchOutcome.Unhandled, Labels.RowNotAvailable(action.Cli)));
    }

    private static string? SubjectOf(NeedsYouEntry entry, string kind) =>
        entry.Subject is { } subject && string.Equals(subject.Kind, kind, StringComparison.Ordinal) && subject.Id.Length > 0 ? subject.Id : null;

    // The run's own id, from the row's open target: its subject spells the '@' of a run id as '.', which no route takes.
    private static string? RunOf(NeedsYouEntry entry) =>
        DeepLink.TryParse(entry.Open?.Route, out var link) && link.Kind == DeepLinkKind.WorkflowRun ? link.Subject : null;

    private async Task<NeedsYouDispatch> Revive(string launch, string cli)
    {
        if (_apiUrl() is not { } url || !_launches.Add(launch))
        {
            return Busy();
        }

        try
        {
            return Reply(await _api.ReviveSession(url, launch, CancellationToken.None).ConfigureAwait(true), cli: cli);
        }
        finally
        {
            _ = _launches.Remove(launch);
        }
    }

    private async Task<NeedsYouDispatch> Seen(string run, string cli)
    {
        if (_apiUrl() is not { } url || !_runs.Add(run))
        {
            return Busy();
        }

        try
        {
            return Reply(await _api.MarkWorkflowRunSeen(url, run, CancellationToken.None).ConfigureAwait(true), cli: cli);
        }
        finally
        {
            _ = _runs.Remove(run);
        }
    }

    private async Task<NeedsYouDispatch> Service(string action, string name)
    {
        if (_apiUrl() is not { } url || !_services.Add(name))
        {
            return Busy();
        }

        try
        {
            if (string.Equals(action, PauseAction, StringComparison.Ordinal))
            {
                return Reply(await _api.PauseService(url, name, CancellationToken.None).ConfigureAwait(true));
            }

            return string.Equals(action, ResumeServiceAction, StringComparison.Ordinal)
                ? Reply(await _api.ResumeService(url, name, CancellationToken.None).ConfigureAwait(true))
                : Reply(await _api.RunService(url, name, CancellationToken.None).ConfigureAwait(true));
        }
        finally
        {
            _ = _services.Remove(name);
        }
    }

    // A null answer is a send that did not go out: one for this target was in flight, or no endpoint is known. A refusal reads like an approval's: code, words, the row's command.
    private static NeedsYouDispatch Reply<T>(Result<T>? answer, string sent = "Sent.", string cli = "") => answer switch
    {
        null => Busy(),
        { IsError: true } refused => new NeedsYouDispatch(DispatchOutcome.Refused, Labels.ApproveRefusal(refused.Error.Code, refused.Error.Message, cli)),
        _ => new NeedsYouDispatch(DispatchOutcome.Sent, sent),
    };

    private static NeedsYouDispatch Busy() => new(DispatchOutcome.Busy, Labels.RowSending);
}
