using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.StartSession;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the list of agents says when one is missing, and that a slow agent holds up no other (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentChoicesServiceTests
{
    private static readonly AgentEntry[] _three = [AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity];

    private static async Task<IReadOnlyList<AgentChoice>> List(AgentEntry[] entries, FakeStartChecks checks, IModelCatalog models, CancellationToken token)
    {
        var stops = new AgentLimitStops(new FakeLaunchFiles(), new AgentLaunches(), TimeProvider.System);
        var service = new ListAgentChoicesService(new AgentCatalog(entries), checks, models, [], stops, TimeProvider.System, UseKey.Picker(new InMemoryProfiles(), checks, new AgentCatalog(entries)));
        return (await service.Handle(new ListAgentChoicesRequest(), token)).Value.Agents;
    }

    [Fact]
    public async Task An_agent_that_is_not_installed_has_no_problem_with_its_model_list()
    {
        var agents = await List(_three, new FakeStartChecks { Installed = false }, new FakeModelCatalog(), TestContext.Current.CancellationToken);

        Assert.All(agents, static a => Assert.Equal((false, "not installed", null), (a.CanStart, a.Why, a.ModelsProblem)));
    }

    [Fact]
    public async Task Cursor_is_not_listed_when_the_agent_catalog_does_not_have_it()
    {
        var agents = await List(_three, new FakeStartChecks(), new FakeModelCatalog(), TestContext.Current.CancellationToken);

        Assert.Equal(["antigravity", "claude-code", "codex"], agents.Select(static a => a.Id.Value), StringComparer.Ordinal);
    }

    // why: the catalog gives Cursor a documented list when its own can't be read, and nobody checked that those models are there
    [Fact]
    public async Task Cursors_documented_list_is_not_offered_as_its_models()
    {
        var unread = new FakeModelCatalog().With(AgentEntries.Cursor.Id, [.. CursorModels.Read(output: null)]).With(AgentEntries.ClaudeCode.Id, [.. ClaudeModels.Catalog]);
        var read = new FakeModelCatalog().With(AgentEntries.Cursor.Id, [.. CursorModels.Read("auto - Auto")]);

        var without = await List([.. _three, AgentEntries.Cursor], new FakeStartChecks(), unread, TestContext.Current.CancellationToken);
        var with = await List([.. _three, AgentEntries.Cursor], new FakeStartChecks(), read, TestContext.Current.CancellationToken);

        Assert.Empty(without[^1].Models);
        Assert.Equal("its model list could not be read", without[^1].ModelsProblem);
        Assert.NotEmpty(without[1].Models);   // Claude Code's own list is a fixed one too, and it is the real one
        Assert.Equal(("auto", null), (Assert.Single(with[^1].Models).Id, with[^1].ModelsProblem));
    }

    [Fact(Timeout = 10_000)]
    public async Task The_agents_are_asked_for_their_models_at_the_same_time()
    {
        var agents = await List(_three, new FakeStartChecks(), new AnswersWhenAllAsked(_three.Length), TestContext.Current.CancellationToken);

        Assert.All(agents, static a => Assert.Equal("only", Assert.Single(a.Models).Id));
    }

    [Fact]
    public async Task Each_model_carries_its_effort_values_and_default_or_null_when_it_has_none()
    {
        var catalog = new FakeModelCatalog()
            .With(AgentEntries.Codex.Id, new ModelFacts("gpt-5.4", "GPT-5.4", ModelSource.Discovered, 0) { Efforts = ["low", "medium", "high"], DefaultEffort = "medium" })
            .With(AgentEntries.ClaudeCode.Id, [.. ClaudeModels.Catalog])
            .With(AgentEntries.Antigravity.Id, new ModelFacts("gemini-pro", "Gemini Pro", ModelSource.Discovered, 0) { Efforts = EffortLevels.Antigravity })
            .With(AgentEntries.Cursor.Id, new ModelFacts("auto", "Auto", ModelSource.Discovered, 0));

        var agents = await List([.. _three, AgentEntries.Cursor], new FakeStartChecks(), catalog, TestContext.Current.CancellationToken);

        var codex = Assert.Single(agents.Single(static a => a.Id.Value == "codex").Models);
        Assert.Equal(["low", "medium", "high"], codex.Effort?.Values, StringComparer.Ordinal);
        Assert.Equal("medium", codex.Effort?.Default);
        var claude = agents.Single(static a => a.Id.Value == "claude-code").Models[0];
        Assert.Equal(EffortLevels.Claude, claude.Effort?.Values, StringComparer.Ordinal);
        Assert.Null(claude.Effort?.Default);
        var agy = Assert.Single(agents.Single(static a => a.Id.Value == "antigravity").Models);
        Assert.Equal(EffortLevels.Antigravity, agy.Effort?.Values, StringComparer.Ordinal);
        Assert.Null(agy.Effort?.Default);
        var cursor = Assert.Single(agents.Single(static a => a.Id.Value == "cursor").Models);
        Assert.Null(cursor.Effort);
    }

    /// <summary>Answers nobody until every agent was asked, so asking one after the other never ends.</summary>
    private sealed class AnswersWhenAllAsked(int agents) : IModelCatalog
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _asked;

        public async ValueTask<IReadOnlyList<ModelFacts>> ModelsOf(AgentId agent, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _asked) == agents)
            {
                _all.SetResult();
            }

            await _all.Task.WaitAsync(cancellationToken);
            return [new ModelFacts("only", "Only", ModelSource.Discovered)];
        }
    }
}
