using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

// The start itself. One press never makes two agents: the request is kept before it goes out, and while nothing final was heard of it,
// only the same key and the same words go out again, also from a new form or after the app was ended.
internal sealed partial class StartViewModel
{
    private string _actId = string.Empty;
    private StartAgentRequest? _lost;   // sent, and nothing final heard of it
    private DateTimeOffset _sentAt;
    private int _attempt;
    private bool _ended;   // the computer says that the agent of the kept start is over: the same key gets that answer each time

    /// <summary>Gets or sets a value indicating whether the agent gets its own worktree.</summary>
    public bool Worktree
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(WorktreeSpoken));
        }
    }

    /// <summary>Gets what a screen reader says of the worktree switch.</summary>
    public string WorktreeSpoken => Worktree ? "Own worktree, on" : "Own worktree, off";

    /// <summary>Gets a value indicating whether a start is under way.</summary>
    public bool IsStarting { get; private set; }

    /// <summary>Gets a value indicating whether a start was sent and it is not known what came of it.</summary>
    public bool IsUnsure => _lost is not null;

    /// <summary>Gets what happens with the start, or why it didn't count; null when there is nothing to say.</summary>
    public string? Status { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether the status says that the computer did not start the agent.</summary>
    public bool IsRefused => Status is not null && !IsStarting && !IsUnsure;

    /// <summary>Gets a value indicating whether the start that is not settled can be given up.</summary>
    public bool CanForget => IsUnsure && !IsStarting;

    /// <summary>Gets when the start that is not settled was sent, and what that means; null when there is none.</summary>
    public string? SentNote => CanForget && !_ended ? StartWords.Sent(PhoneTime.Of(_ports.Clock).Dated(_sentAt)) : null;

    // why: the words stay; only the key goes, so the next Start is a new one, and a late answer of this one changes nothing
    private void Drop()
    {
        if (!CanForget)
        {
            return;
        }

        _ports.Prompt.Keep(null);
        (_lost, _ended, Status, _actId, _attempt) = (null, false, null, _ports.NewActId(), _attempt + 1);
        Changed();
    }

    // a start kept from before: this form shows it as one whose answer is missing
    private void Restore()
    {
        if (_ports.Prompt.Sent() is not { } kept)
        {
            _actId = _ports.NewActId();
            return;
        }

        var sent = kept.Request;
        (_sentAt, _lost, _actId, _prompt, Worktree, Status) = (kept.At, sent, sent.ActId, sent.Prompt ?? string.Empty, sent.Worktree, StartWords.Unsure);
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
        _sentAt = checking ? _sentAt : _ports.Clock.GetUtcNow();
        if (!TryKeep(new SentStart(request, _sentAt)))
        {
            return;
        }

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

        // why: an earlier attempt may have settled this start while this one waited
        if (!string.Equals(request.ActId, _actId, StringComparison.Ordinal))
        {
            return;
        }

        // why: the button has to work again, so the answer is taken when it comes
        (IsStarting, _lost, Status) = (false, request, StartWords.MayBeStarting);
        Changed();
        _ = Late(request, checking, attempt, answer);
    }

    private bool TryKeep(SentStart start)
    {
        try
        {
            _ports.Prompt.Keep(start);
            return true;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Status = StartWords.NotKept;
            Changed();
            return false;
        }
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
        if (string.Equals(_ports.Prompt.Sent()?.Request.ActId, request.ActId, StringComparison.Ordinal))
        {
            _ports.Prompt.Keep(null);
            Prompt = string.Empty;
        }

        (_lost, _ended, _picked, Status, _actId) = (null, false, false, null, _ports.NewActId());
        Changed();

        // why: the answer to a phone names no host; the computer names the session after the key
        _ports.Started("sindri-" + request.ActId, _open);
    }

    private void Failed(StartAgentRequest request, bool checking, Error error)
    {
        // why: a code of this app means that the computer's own answer never arrived. And no refusal of a check says that the first send
        // started nothing: the computer checks the repo and the agent again before it looks for the session. In both the agent may be running.
        var lost = error.Code.StartsWith("SND-UI-", StringComparison.Ordinal);
        if (lost || checking)
        {
            // why: an older Sindri has no such code; its refusal is read like any other refused check
            _ended = string.Equals(error.Code, "SND-AGENT-021", StringComparison.Ordinal);
            (_lost, Status) = (request, _ended ? StartWords.Ended : LostWords(request, lost, error));
            Changed();
            return;
        }

        if (string.Equals(_ports.Prompt.Sent()?.Request.ActId, request.ActId, StringComparison.Ordinal))
        {
            _ports.Prompt.Keep(null);
        }

        (_lost, Status) = (null, StartWords.Refused(error, AgentName(request)));
        Changed();
        Reload.Execute(parameter: null);   // the refusal may say that the repos or the agents have changed
    }

    // why: the time limit alone says only that the answer is slow
    private string LostWords(StartAgentRequest request, bool lost, Error error) =>
        SindriUiErrors.IsDeadline(error) ? StartWords.MayBeStarting : lost ? StartWords.Unsure : StartWords.StillUnsure(error, AgentName(request));

    private string AgentName(StartAgentRequest request) =>
        _agents.FirstOrDefault(a => string.Equals(a.Id, request.Agent, StringComparison.Ordinal))?.Label ?? request.Agent;
}
