using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>The ports a one-off start needs, as doubles: a profile with the repo 'demo', a catalog with Claude Code and Codex, a fake tmux host, a fake worktree maker and an environment map.</summary>
internal sealed class StartRig : IDisposable
{
    public const string RepoPath = "/work/demo";

    public StartRig()
    {
        var profile = SliceHarness.Profile();
        _ = Base.Profiles.Save(profile with { Profile = profile.Profile with { Repos = [new RepoEntry("demo", RepoPath)] } }, Token).AsTask().GetAwaiter().GetResult();
        _ = Base.HoldLease().GetAwaiter().GetResult();
        Checks.Folders.Add(RepoPath);
        _human = Base.Callers.Enter(A.Caller().Human().Build());
    }

    private readonly IDisposable _human;

    public void Dispose() => _human.Dispose();

    /// <summary>Runs the next calls as an agent session: starting an agent is for the person (agents spec §15.2).</summary>
    public IDisposable AsSession() => Base.Callers.Enter(A.Caller().Session().Build());

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public SliceHarness Base { get; } = new();

    public FakeSessionHost Host { get; } = new();

    public FakeStartChecks Checks { get; } = new();

    public FakeOneOffWorktrees Worktrees { get; } = new();

    public FakeStartChoices Choices { get; } = new();

    public FakeEnvironment Environment { get; } = new();

    public OpenGate Gate { get; } = new();

    public FakeShutdown Shutdown { get; } = new();

    /// <summary>Sets 'workflow.agent.use' of the profile; null leaves the key out.</summary>
    public void Use(string? use)
    {
        if (use is not null)
        {
            Base.Profiles.Live = UseKey.On(Base.Profiles.Live.Value.Profile, use);
        }
    }

    public IAgentCatalog Catalog { get; set; } = new AgentCatalog(SessionData.Agents);

    public StartedSessions Book => field ??= new(Base.Store, Base.Events);

    public StartSessionService Service() => Service(Book);

    /// <summary>The service as a later process has it: the same ledger and host, nothing in memory.</summary>
    public StartSessionService Restarted() => Service(new StartedSessions(Base.Store, Base.Events));

    private StartSessionService Service(IStartedSessions book) =>
        new(
            new StartPreflight(Base.Profiles, Catalog, Checks, Host, new AgentPicker(Catalog, Checks, Base.Profiles)),
            new DetachedStart(new StartLaunch(Worktrees, Host, Host, Environment, Base.Clock), book, Host, Shutdown, Base.Clock),
            new StartRecord(Choices, Base.Store, Base.Held, Base.Events, Gate),
            Host, book, Base.Callers);

    public Features.RemoveSessionWorktree.RemoveSessionWorktreeService RemoveService() => new(Book, Worktrees, Base.Callers, Host, new OpenGate(), Removals);

    public Core.Worktrees.WorktreeRemovals Removals => field ??= new(Base.Clock);
}
