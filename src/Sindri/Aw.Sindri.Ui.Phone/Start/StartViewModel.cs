using System.Security.Cryptography;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Start;

/// <summary>
/// The form that starts an agent on the computer: prompt, repo, agent, worktree and Start. One of them lasts as long as the computer's tabs, so Back
/// keeps what was typed, a start under way and a start whose answer was lost. Disposing only says that it left the screen.
/// </summary>
internal sealed partial class StartViewModel : ObservableObject, IPhoneTab, IDisposable
{
    internal const int MaxPrompt = 8000;

    // how long the form waits before it says that the start may still be going
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    private readonly StartPorts _ports;
    private IReadOnlyList<StartRepoView> _repos = [];
    private IReadOnlyList<StartAgentView> _agents = [];
    private StartRepoView? _repo;
    private StartAgentView? _agent;
    private int? _listed;   // the row whose list is open
    private bool _picked;   // by hand, since the last start: the last start's choices no longer lead
    private string? _wantedRepo;
    private string? _wantedAgent;
    private bool _stale;   // the link was lost since the lists were last read
    private string _prompt;
    private bool _open;

    /// <summary>A form over one computer.</summary>
    /// <param name="ports">What it needs.</param>
    internal StartViewModel(StartPorts ports)
    {
        _ports = ports;
        _prompt = ports.Prompt.Read();
        NoForm = StartWords.Reading;
        Restore();
        Reload = new PhoneCommand(Read);
        Go = new PhoneCommand(Send);
        Forget = new PhoneCommand(Drop);
    }

    /// <summary>The form of the connected computer.</summary>
    /// <param name="context">What a tab of that computer gets.</param>
    /// <param name="started">A start was answered.</param>
    /// <returns>The form.</returns>
    internal static StartViewModel For(PhoneTabContext context, Action<string, bool> started) => new(new StartPorts(
        context.Computer.Name,
        token => context.Api.LastStart(context.Address(), token),

        // why: no token: leaving the form or the app must not cancel a start on the computer
        request => context.Api.Start(context.Address(), request, CancellationToken.None),
        static () => RandomNumberGenerator.GetHexString(16, lowercase: true),
        context.Prompt,
        () => Task.Delay(_patience, context.Clock),
        context.Clock,
        started));

    /// <summary>Gets the line that says where the agent starts.</summary>
    public string Where => StartWords.On(_ports.Computer);

    /// <inheritdoc />
    public PhoneCommand Reload { get; }

    /// <summary>Gets what Start, or "Check again", does.</summary>
    public PhoneCommand Go { get; }

    /// <summary>Gets what "Forget this start" does.</summary>
    public PhoneCommand Forget { get; }

    /// <summary>Gets or sets the first prompt; it may be empty.</summary>
    public string Prompt
    {
        get => _prompt;
        set
        {
            var text = value ?? string.Empty;
            if (!string.Equals(_prompt, text, StringComparison.Ordinal))
            {
                Set(ref _prompt, text);
                _ports.Prompt.Write(text);
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the agent gets its own worktree.</summary>
    public bool Worktree { get; set => Set(ref field, value); }

    /// <summary>Gets the repos.</summary>
    public IReadOnlyList<StartChoice> Repos => Rows.Count > 0 ? Rows[0].Choices : [];

    /// <summary>Gets the agents; one that isn't ready says why.</summary>
    public IReadOnlyList<StartChoice> Agents => Rows.Count > 1 ? Rows[1].Choices : [];

    /// <summary>Gets the card's rows that open a list: the repo's and the agent's.</summary>
    public IReadOnlyList<StartRow> Rows { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets why there is nothing to pick from, or null.</summary>
    public string? NoForm { get; private set; }

    /// <summary>Gets <see cref="NoForm"/> while there is nothing to pick from: it leads the page.</summary>
    public string? NoFormFirst => HasChoices ? null : NoForm;

    /// <summary>Gets <see cref="NoForm"/> over choices read before: it follows them, so that no row moves under a finger.</summary>
    public string? NoFormLast => HasChoices ? NoForm : null;

    /// <summary>Gets a value indicating whether there are repos and agents to pick from.</summary>
    public bool HasChoices => _repos.Count > 0 && _agents.Count > 0;

    /// <summary>Gets a value indicating whether there is a button: not on a computer that can't be asked, or when asking again changes nothing.</summary>
    public bool HasStart => !_ended && (HasChoices || IsUnsure || string.Equals(NoForm, StartWords.Reading, StringComparison.Ordinal));

    /// <summary>Gets a value indicating whether the read failed or named no repo, so it can be tried again.</summary>
    public bool Unread { get; private set; }

    /// <summary>Gets a value indicating whether "Try again" leads the page.</summary>
    public bool UnreadFirst => Unread && !HasChoices;

    /// <summary>Gets a value indicating whether "Try again" follows the choices.</summary>
    public bool UnreadLast => Unread && HasChoices;

    /// <summary>Gets the note on the picked repo, or null.</summary>
    public string? RepoNote => _repo switch
    {
        null when HasChoices && _wantedRepo is { } name => StartWords.RepoGone(name),
        { Onboarded: false } => StartWords.NotOnboarded,
        _ => null,
    };

    /// <summary>Gets why the picked agent can't be started, or null.</summary>
    public string? AgentNote => _agent switch
    {
        { Installed: false } agent => StartWords.NotInstalled(agent.Label),
        { SignedIn: false } agent => StartWords.NotSignedIn(agent.Label),
        _ => null,
    };

    /// <summary>Gets the command to run on the computer for the picked agent, or null.</summary>
    public string? Command => AgentNote is not null && _agent?.SignInCommand is { Length: > 0 } command ? command : null;

    /// <summary>Gets a value indicating whether the form can be changed.</summary>
    public bool CanEdit => !IsStarting && !IsUnsure;

    /// <summary>Gets a value indicating whether a tap on the button does something.</summary>
    public bool CanStart => !IsStarting && !_ended && (IsUnsure || (!_stale && HasChoices && _repo is not null && _agent is { Installed: true, SignedIn: true }));

    /// <summary>Gets the button's words.</summary>
    public string ButtonLabel => IsUnsure ? StartWords.CheckAgain : StartWords.Start;

    /// <summary>The form came onto the screen.</summary>
    /// <returns>The form.</returns>
    internal StartViewModel Opened()
    {
        _open = true;
        return this;
    }

    /// <summary>The form left the screen; what it holds stays.</summary>
    public void Dispose()
    {
        _open = false;
        _ports.Prompt.Flush();
    }

    void IPhoneTab.LinkLost()
    {
        _stale = true;   // a first read that the loss cuts is made again too
        NoForm = StartWords.Reading;
        Changed();
    }

    // why: no read comes by itself any more, so the line that promised one goes
    void IPhoneTab.LinkGaveUp()
    {
        _stale = true;   // a form that opened without a link never heard of the loss
        if (string.Equals(NoForm, StartWords.Reading, StringComparison.Ordinal))
        {
            NoForm = null;
            Changed();
        }
    }

    // why: nothing else reads an open form again when the link is back
    void IPhoneTab.Shown(bool on)
    {
        if (on && _stale)
        {
            if (NoForm is null && !HasChoices)
            {
                NoForm = StartWords.Reading;
                Changed();
            }

            _ = Reload.Fresh();   // why: the read from before the loss may still run, and it ends with no answer
        }
    }

    private async Task Read()
    {
        if (Unread)
        {
            (NoForm, Unread) = (StartWords.Reading, false);   // a tap on "Try again" shows that it reads
            Changed();
        }

        var read = await _ports.Read(CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            NoForm = StartWords.Unread(read.Error);   // what was read before stays picked, under this line
        }
        else
        {
            _stale = false;
            Take(read.Value);
        }

        Unread = read.IsError || string.Equals(NoForm, StartWords.NoRepo, StringComparison.Ordinal);
        Changed();
    }

    private void Take(AgentLastStartView view)
    {
        (_repos, _agents) = (view.Repos ?? [], view.Agents ?? []);
        NoForm = WhyNoForm(view);
        PickRepo(_picked ? _wantedRepo : view.Repo);
        PickAgent(_picked ? _wantedAgent : view.Agent);
        Draw();
    }

    private static string? WhyNoForm(AgentLastStartView view) => view switch
    {
        { Repos: null } or { Agents: null } => StartWords.Older,
        { Repos.Count: 0 } => StartWords.NoRepo,
        _ => null,
    };

    // why: a repo that was picked and is gone stays unpicked; the agent never starts in another one unasked
    private void PickRepo(string? name)
    {
        _wantedRepo = name;
        _repo = name is null
            ? (_repos.Count > 0 ? _repos[0] : null)
            : _repos.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.Ordinal));
    }

    // why: an agent that can't be started is picked only when the person or the last start says so
    private void PickAgent(string? id) =>
        _agent = _agents.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.Ordinal))
            ?? _agents.FirstOrDefault(static a => a is { Installed: true, SignedIn: true })
            ?? (_agents.Count > 0 ? _agents[0] : null);

    private void Draw()
    {
        IReadOnlyList<StartChoice> repos = [.. _repos.Select(r => new StartChoice(
            r.Name, Reason: null, string.Equals(r.Name, _repo?.Name, StringComparison.Ordinal), new PhoneCommand(() => Pick(r, _agent))))];
        IReadOnlyList<StartChoice> agents = [.. _agents.Select(a => new StartChoice(
            a.Label, StartWords.NotReady(a), string.Equals(a.Id, _agent?.Id, StringComparison.Ordinal), new PhoneCommand(() => Pick(_repo, a))))];
        Rows =
        [
            new(StartWords.Repo, _repo?.Name ?? string.Empty, _listed == 0, new PhoneCommand(() => Toggle(0)), repos),
            new(StartWords.Agent, _agent?.Label ?? string.Empty, _listed == 1, new PhoneCommand(() => Toggle(1)), agents),
        ];
    }

    // one list at a time
    private void Toggle(int row)
    {
        _listed = _listed == row || !CanEdit ? null : row;
        Draw();
    }

    private void Pick(StartRepoView? repo, StartAgentView? agent)
    {
        if (CanEdit)
        {
            (_repo, _agent, _picked, _listed, Status) = (repo, agent, true, null, null);
            (_wantedRepo, _wantedAgent) = (repo?.Name ?? _wantedRepo, agent?.Id);
            Draw();
            Changed();
        }
    }

    private void Changed()
    {
        foreach (var name in (string[])[nameof(NoForm), nameof(NoFormFirst), nameof(NoFormLast), nameof(UnreadFirst), nameof(UnreadLast), nameof(HasChoices), nameof(HasStart), nameof(Unread), nameof(RepoNote), nameof(AgentNote), nameof(Command), nameof(CanEdit), nameof(CanStart), nameof(ButtonLabel), nameof(SentNote), nameof(CanForget), nameof(IsRefused)])
        {
            OnChanged(name);
        }
    }
}
