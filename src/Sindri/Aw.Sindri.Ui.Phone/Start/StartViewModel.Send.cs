using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.Start;

// The start itself: one tap is one start, and a start whose answer was lost is asked for again with the same key and the same words.
internal sealed partial class StartViewModel
{
    private string _actId;
    private StartAgentRequest? _lost;   // sent, and no answer came

    /// <summary>Gets a value indicating whether a start is under way.</summary>
    public bool IsStarting { get; private set; }

    /// <summary>Gets a value indicating whether a start was sent and its answer never came.</summary>
    public bool IsUnsure => _lost is not null;

    /// <summary>Gets what happens with the start, or why it didn't count; null when there is nothing to say.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    private async Task Send()
    {
        if (!CanStart || (_lost ?? Request()) is not { } request)
        {
            return;
        }

        // The owner's check (Touch ID, IAppLock.Unlock) would go here, before a first send. The owner decides whether a start asks for it.
        IsStarting = true;
        _listed = null;
        Draw();
        Status = IsUnsure ? StartWords.Checking : request.Worktree ? StartWords.MakingWorktree : StartWords.Starting;
        Changed();
        Result<AgentStartedView> answer;
        try
        {
            answer = await _ports.Send(request).ConfigureAwait(true);
        }
        finally
        {
            IsStarting = false;
        }

        if (answer.IsSuccess)
        {
            Succeeded(request);
        }
        else
        {
            Failed(request, answer.Error);
        }
    }

    private StartAgentRequest? Request() => _repo is { } repo && _agent is { } agent
        ? new StartAgentRequest(repo.Name, agent.Id, string.IsNullOrWhiteSpace(Prompt) ? null : Prompt, Worktree, _actId)
        : null;

    private void Succeeded(StartAgentRequest request)
    {
        (_lost, _picked, Status, Prompt, _actId) = (null, false, null, string.Empty, _ports.NewActId());
        Changed();

        // why: the answer to a phone names no host; the computer names the session after the key
        _ports.Started("sindri-" + request.ActId, _open);
    }

    private void Failed(StartAgentRequest request, Error error)
    {
        // why: a code of this app means that the computer's own answer never arrived, so it may have started
        if (error.Code.StartsWith("SND-UI-", StringComparison.Ordinal))
        {
            (_lost, Status) = (request, StartWords.Unsure);
            Changed();
            return;
        }

        var agent = _agents.FirstOrDefault(a => string.Equals(a.Id, request.Agent, StringComparison.Ordinal))?.Label ?? request.Agent;
        (_lost, Status) = (null, StartWords.Refused(error, agent));
        Changed();
        Reload.Execute(parameter: null);   // the refusal may say that the repos or the agents have changed
    }
}
