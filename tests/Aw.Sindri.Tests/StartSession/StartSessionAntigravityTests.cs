using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>A one-off Antigravity start (issue 6551): agy asks whether it may trust a new folder and waits, so the start gives the folder as trusted for that session.</summary>
public sealed class StartSessionAntigravityTests : IDisposable
{
    private readonly StartRig _r = new();

    public StartSessionAntigravityTests()
    {
        _r.Catalog = new AgentCatalog([.. SessionData.Agents, AgentEntries.Antigravity]);
    }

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

    [Theory, Trait("Lane", "unit")]
    [InlineData("antigravity", "neon-low", new[] { "--model", "neon-low", "--prompt-interactive", "say hello" })]
    [InlineData("claude-code", "haiku", new[] { "--model", "haiku", "--", "say hello" })]
    [InlineData("codex", "gpt-5", new[] { "-m", "gpt-5", "--", "say hello" })]
    public async Task A_picked_model_comes_before_the_prompt(string agent, string model, string[] tail)
    {
        _r.Catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]);
        _ = _r.Models.With(AgentId.From(agent), new ModelFacts(model, model, ModelSource.Discovered));

        var started = await _r.Service().Handle(Picked(agent, model), TestContext.Current.CancellationToken);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        Assert.Equal(tail, Assert.Single(_r.Host.Started).Argv.TakeLast(4), StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("gone")]
    [InlineData("--yolo")]
    public async Task A_model_the_agent_does_not_list_starts_nothing(string model)
    {
        _r.Catalog = new AgentCatalog([AgentEntries.ClaudeCode]);
        _ = _r.Models.With(AgentId.From("claude-code"), new ModelFacts("haiku", "Haiku", ModelSource.Discovered));

        var refused = await _r.Service().Handle(Picked("claude-code", model), TestContext.Current.CancellationToken);

        Assert.True(refused.IsError);
        Assert.Empty(_r.Host.Started);
    }

    private static StartSessionRequest Picked(string agent, string model) =>
        new(RepoName.From("demo"), AgentId.From(agent), "say hello", Worktree: false, ActId.From("k3j9x0a1"), model);

    private static string Trusting(string folder) => $$"""{"trustedWorkspaces":["{{folder}}"]}""";

    private async Task<HostSession> Start(string? prompt, bool worktree)
    {
        var request = new StartSessionRequest(RepoName.From("demo"), AgentEntries.Antigravity.Id, prompt, worktree, ActId.From("k3j9x0a1"));
        var started = await _r.Service().Handle(request, TestContext.Current.CancellationToken);
        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        return Assert.Single(_r.Host.Started);
    }
}
