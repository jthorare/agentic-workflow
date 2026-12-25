using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>A one-off Antigravity start (issue 6551): agy asks whether it may trust a new folder and waits, so the start gives the folder as trusted for that session.</summary>
public sealed class StartSessionAntigravityTests : IDisposable
{
    private static readonly AgentEntry _antigravity = new(AgentId.From("antigravity"), Label: "Antigravity", Bin: "agy", ProcessName: "agy", Transcripts: null, Resume: null)
    {
        PolicyForm = PolicyForm.Antigravity,
    };

    private readonly StartRig _r = new();

    public StartSessionAntigravityTests() => _r.Catalog = new AgentCatalog([.. SessionData.Agents, _antigravity]);

    public void Dispose() => _r.Dispose();

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_session_folder_is_trusted_and_the_prompt_stays_last(bool worktree)
    {
        var session = await Start("say hello", worktree);

        Assert.Equal(["agy", "--dangerously-skip-permissions", "--settings", Trusting(session.WorkDir), "--prompt-interactive", "say hello"], session.Argv);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_start_without_a_prompt_also_trusts_the_folder()
    {
        var session = await Start(prompt: null, worktree: true);

        Assert.Equal(["agy", "--dangerously-skip-permissions", "--settings", Trusting(session.WorkDir)], session.Argv);
    }

    private static string Trusting(string folder) => $$"""{"trustedWorkspaces":["{{folder}}"]}""";

    private async Task<HostSession> Start(string? prompt, bool worktree)
    {
        var request = new StartSessionRequest(RepoName.From("demo"), _antigravity.Id, prompt, worktree, ActId.From("k3j9x0a1"));
        var started = await _r.Service().Handle(request, TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        return Assert.Single(_r.Host.Started);
    }
}
