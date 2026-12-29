using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Features.GetLastStart;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.Sessions;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.GetLastStart;

/// <summary>GET /sindri/sessions/last-start (agents spec §15.4, A7): the repo and agent of the last 2xx start; both null, never an error, when the file is absent or unreadable.</summary>
public sealed class GetLastStartTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-laststart-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private StartChoicesFile File_() => new(new FixedHome(_home));

    private readonly FakeStartChecks _checks = new();
    private readonly InMemorySetupFacts _facts = new();
    private readonly SliceHarness _slice = new();

    private GetLastStartService Service(IStartChoices choices)
    {
        var catalog = new AgentCatalog(SessionData.Agents);
        return new(choices, catalog, _checks, _facts, new AgentPicker(catalog, _checks, _slice.Profiles));
    }

    private async Task<(string? Repo, string? Agent)> Ask(IStartChoices choices)
    {
        var view = await View(choices);
        return (view.Repo, view.Agent);
    }

    private async Task<LastStartView> View(IStartChoices choices) => (await Service(choices).Handle(new GetLastStartRequest(), Token)).Value;

    private static IEnumerable<string> Ids(LastStartView view) => view.Agents.Select(static a => a.Id.Value);

    [Fact, Trait("Lane", "unit")]
    public async Task The_agent_a_plain_start_takes_stands_first_and_the_others_follow()
    {
        _ = _checks.NotInstalled.Add("antigravity");

        Assert.Equal(["claude-code", "antigravity", "codex"], Ids(await View(File_())), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Only_the_agents_of_the_key_are_offered_and_a_last_one_outside_it_is_forgotten()
    {
        _slice.Profiles.Live = UseKey.Profile("claude-code");
        var choices = File_();
        await choices.Remember("demo", "codex", Token);

        var view = await View(choices);

        Assert.Equal(["claude-code"], Ids(view), StringComparer.Ordinal);
        Assert.Equal(("demo", null), (view.Repo, view.Agent));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Present_answers_what_the_last_start_remembered()
    {
        var choices = File_();
        await choices.Remember("demo", "codex", Token);

        Assert.Equal(("demo", "codex"), await Ask(choices));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Absent_answers_both_null()
        => Assert.Equal((null, null), await Ask(File_()));

    [Theory, Trait("Lane", "unit")]
    [InlineData("{not json")]
    [InlineData("[1,2]")]
    [InlineData("")]
    [InlineData("""{"repo":3,"agent":null}""")]
    public async Task A_corrupt_file_answers_both_null_and_no_error(string text)
    {
        await File.WriteAllTextAsync(Path.Combine(_home, StartChoicesFile.FileName), text, Token);

        var result = await Service(File_()).Handle(new GetLastStartRequest(), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal((null, null), (result.Value.Repo, result.Value.Agent));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_fake_and_the_file_agree_on_a_remembered_choice()
    {
        var fake = new FakeStartChoices();
        await fake.Remember("web", "claude-code", Token);

        Assert.Equal(("web", "claude-code"), await Ask(fake));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_answer_names_each_repo_and_whether_setup_counts_it_done_and_nothing_else_about_it()
    {
        _facts.RepoAnswer = new RepoFact(2) { Items = new SetupItems([new SetupItem("demo", SetupState.Done, "On main at 1a2b3c4"), new SetupItem("web", SetupState.Todo, Detail: null)]) };

        var view = await View(File_());

        Assert.Equal([new LastStartRepo("demo", Onboarded: true), new LastStartRepo("web", Onboarded: false)], view.Repos);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Repos_that_cant_be_read_answer_an_empty_list_and_no_error()
    {
        _facts.RepoAnswer = Kernel.KernelErrors.Unavailable.With("the profile can't be read");

        Assert.Empty((await View(File_())).Repos);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task The_answer_names_each_offered_agent_with_what_the_start_check_says(bool installed, bool signedIn)
    {
        (_checks.Installed, _checks.SignedIn) = (installed, signedIn);
        var catalog = new AgentCatalog(SessionData.Agents);

        var view = await View(File_());

        string[] order = installed && signedIn ? ["claude-code", "antigravity", "codex"] : ["antigravity", "claude-code", "codex"];
        Assert.Equal(order, Ids(view), StringComparer.Ordinal);
        foreach (var agent in view.Agents)
        {
            var entry = catalog.Resolve(agent.Id);
            var expected = entry is null
                ? new LastStartAgent(agent.Id, agent.Id.Value, Installed: false, SignedIn: false, agent.Id.Value)
                : new LastStartAgent(agent.Id, entry.Label, installed, signedIn, entry.Bin + " login");
            Assert.Equal(expected, agent);
        }
    }

    private sealed class FixedHome(string path) : ISindriHome
    {
        public string Path => path;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sign_in_command_names_the_executable_without_its_folder()
    {
        var catalog = new AgentCatalog([SessionData.Claude with { Bin = "/work/tools/claude" }]);
        var service = new GetLastStartService(new FakeStartChoices(), catalog, _checks, _facts, new AgentPicker(catalog, _checks, _slice.Profiles));

        var view = (await service.Handle(new GetLastStartRequest(), TestContext.Current.CancellationToken)).Value;

        Assert.Equal("claude login", view.Agents[0].SignInCommand);
    }
}
