using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.Start;

// The start itself. One press never makes two agents: the request is kept before it goes out, and while nothing final was heard of it,
// only the same key and the same words go out again, also from a new form or after the app was ended.
internal sealed partial class StartViewModel
{
    private string _actId = string.Empty;
    private StartAgentRequest? _lost;   // sent, and nothing final heard of it
    private int _attempt;

    /// <summary>Gets a value indicating whether a start is under way.</summary>
    public bool IsStarting { get; private set; }

    /// <summary>Gets a value indicating whether a start was sent and it is not known what came of it.</summary>
    public bool IsUnsure => _lost is not null;

    /// <summary>Gets what happens with the start, or why it didn't count; null when there is nothing to say.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    // a start kept from before: this form shows it as one whose answer is missing
    private void Restore()
    {
        if (_ports.Prompt.Sent() is not { } sent)
        {
            _actId = _ports.NewActId();
            return;
        }

        (_lost, _actId, _prompt, Worktree, Status) = (sent, sent.ActId, sent.Prompt ?? string.Empty, sent.Worktree, StartWords.Unsure);
        (_wantedRepo, _wantedAgent, _picked) = (sent.Repo, sent.Agent, true);
    }

    private async Task Send()
    {
        if (!CanStart || (_lost ?? Request()) is not { } request)
        {
            return;
        }

        // The owner's check (Touch ID, IAppLock.Unlock) would go here, before a first send. The owner decides whether a start asks for it.
        var checking = IsUnsure;
        var attempt = ++_attempt;
        _ports.Prompt.Keep(request);
        IsStarting = true;
        _listed = null;
        Draw();
        Status = checking ? StartWords.Checking : request.Worktree ? StartWords.MakingWorktree : StartWords.Starting;
        Changed();
        var answer = _ports.Send(request);
        if (await Task.WhenAny(answer, _ports.Slow()).ConfigureAwait(true) == answer)
        {
            Answered(request, checking, attempt, await answer.ConfigureAwait(true));
            return;
        }

        // why: the button has to work again, so the answer is taken when it comes
        (IsStarting, _lost, Status) = (false, request, StartWords.MayBeStarting);
        Changed();
        _ = Late(request, checking, attempt, answer);
    }

    private async Task Late(StartAgentRequest request, bool checking, int attempt, Task<Result<AgentStartedView>> answer) =>
        Answered(request, checking, attempt, await answer.ConfigureAwait(true));

    private StartAgentRequest? Request() => _repo is { } repo && _agent is { } agent
        ? new StartAgentRequest(repo.Name, agent.Id, string.IsNullOrWhiteSpace(Prompt) ? null : Prompt, Worktree, _actId)
        : null;

    private void Answered(StartAgentRequest request, bool checking, int attempt, Result<AgentStartedView> answer)
    {
        // why: an older attempt's failure says nothing while a newer one is out, and a settled start is settled
        if (!string.Equals(request.ActId, _actId, StringComparison.Ordinal) || (answer.IsError && attempt != _attempt))
        {
            return;
        }

        IsStarting = false;
        if (answer.IsSuccess)
        {
            Succeeded(request);
        }
        else
        {
            Failed(request, checking, answer.Error);
        }
    }

    private void Succeeded(StartAgentRequest request)
    {
        // why: an old form that hears late clears only its own start; the prompt kept now may belong to the next one
        if (string.Equals(_ports.Prompt.Sent()?.ActId, request.ActId, StringComparison.Ordinal))
        {
            _ports.Prompt.Keep(null);
            Prompt = string.Empty;
        }

        (_lost, _picked, Status, _actId) = (null, false, null, _ports.NewActId());
        Changed();

        // why: the answer to a phone names no host; the computer names the session after the key
        _ports.Started("sindri-" + request.ActId, _open);
    }

    private void Failed(StartAgentRequest request, bool checking, Error error)
    {
        // why: a code of this app means that the computer's own answer never arrived; and a check that is refused for a reason of its own
        // says nothing about the first send. In both the agent may be running.
        var lost = error.Code.StartsWith("SND-UI-", StringComparison.Ordinal);
        if (lost || (checking && !StartWords.IsAboutTheStart(error)))
        {
            (_lost, Status) = (request, lost ? StartWords.Unsure : StartWords.Unsure + " " + Refusal(request, error));
            Changed();
            return;
        }

        if (string.Equals(_ports.Prompt.Sent()?.ActId, request.ActId, StringComparison.Ordinal))
        {
            _ports.Prompt.Keep(null);
        }

        (_lost, Status) = (null, Refusal(request, error));
        Changed();
        Reload.Execute(parameter: null);   // the refusal may say that the repos or the agents have changed
    }

    private string Refusal(StartAgentRequest request, Error error) => StartWords.Refused(
        error, _agents.FirstOrDefault(a => string.Equals(a.Id, request.Agent, StringComparison.Ordinal))?.Label ?? request.Agent);
}
