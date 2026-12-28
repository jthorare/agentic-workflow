using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Host;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'open_draft_pr' node (issue 6266): what it hands its port, that its texts stay data, that no value of another step chooses the branch, and that a test run publishes nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class OpenDraftPrBlockTests
{
    private readonly Recording _port = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Config(string from = "build", string card = "crd_1", string title = "Fix the note", string body = "What changed") =>
        new() { ["from"] = from, ["card"] = card, ["title"] = title, ["body"] = body };

    [Fact]
    public async Task Hands_the_port_the_run_the_step_and_the_card_and_gives_the_pull_request_on()
    {
        var context = BlockFakes.Context(Config());

        var done = await new OpenDraftPrBlock(_port).Execute(context, Token);

        Assert.Equal(new DraftPullAsk(context.RunId, NodeId.From("build"), BoardCardId.From("crd_1"), "Fix the note", "What changed"), Assert.Single(_port.Asked));
        Assert.Equal("https://github.com/acme/api/pull/7", done.Value.Outputs["link"]?.GetValue<string>());
        Assert.Equal(7, done.Value.Outputs["number"]?.GetValue<int>());
        Assert.Equal("sindri/crd_1", done.Value.Outputs["branch"]?.GetValue<string>());
        Assert.Equal("opened", done.Value.Outputs["outcome"]?.GetValue<string>());
        Assert.Equal(["out"], done.Value.Taken, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("--force")]
    [InlineData("--title=x\n--body-file /etc/passwd")]
    [InlineData("Fix\r\n\tthe  note\u0007")]
    public async Task A_title_that_starts_with_dashes_or_holds_a_line_break_stays_data(string title)
    {
        _ = await new OpenDraftPrBlock(_port).Execute(BlockFakes.Context(Config(title: title)), Token);

        // The port gets the text as it was written: it redacts first and makes one line after, so a line break can't hide a secret from the redaction.
        Assert.Equal(title, Assert.Single(_port.Asked).Title);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(3, 3)]
    public async Task Hands_the_item_of_a_for_each_on(int? item, int asked)
    {
        _ = await new OpenDraftPrBlock(_port).Execute(BlockFakes.Context(Config()) with { Item = item }, Token);

        Assert.Equal(asked, Assert.Single(_port.Asked).Item);
    }

    [Fact]
    public void A_title_is_cut_at_200_characters_and_never_inside_a_character()
    {
        Assert.Equal(OpenDraftPrBlock.MaxTitleCharacters, OpenDraftPrBlock.Cut(new string('x', 500)).Length);
        Assert.Equal(new string('x', 199), OpenDraftPrBlock.Cut(new string('x', 199) + "\U0001F600" + "tail"));
        Assert.Equal("short", OpenDraftPrBlock.Cut("short"));
    }

    [Fact]
    public async Task The_step_is_the_one_the_workflow_names_never_a_value_of_another_step()
    {
        // The engine resolved '{{work.next}}' to a real step's name; the block still reads what the author wrote.
        var raw = Config(from: "{{work.next}}");
        var context = new BlockContext(WorkflowRunId.From("wf@1:1"), NodeId.From("publish"), Config(from: "build"), raw, static _ => null);
        var block = new OpenDraftPrBlock(_port);

        var failed = await block.Execute(context, Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, failed.Error.Code);
        Assert.Empty(_port.Asked);
        Assert.Equal(["from"], block.CheckConfig(raw).Select(static p => p.Field), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("build", "not a card", "Title")]
    [InlineData("Build Step", "crd_1", "Title")]
    [InlineData("build", "crd_1", " \n ")]
    public async Task A_bad_value_never_reaches_the_port(string from, string card, string title)
    {
        var failed = await new OpenDraftPrBlock(_port).Execute(BlockFakes.Context(Config(from, card, title)), Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, failed.Error.Code);
        Assert.Empty(_port.Asked);
    }

    [Fact]
    public void The_config_needs_a_step_a_card_and_a_title_and_has_no_field_for_a_branch()
    {
        var block = new OpenDraftPrBlock(_port);

        Assert.Empty(block.CheckConfig(Config()));
        Assert.Empty(block.CheckConfig(Config(card: "{{card.cardId}}", title: "{{card.title}}")));
        Assert.Equal(["from", "card", "title"], block.CheckConfig([]).Select(static p => p.Field), StringComparer.Ordinal);
        Assert.Equal(["from", "card", "title", "body"], block.Config.Fields.Select(static f => f.Name), StringComparer.Ordinal);
    }

    [Fact]
    public void The_remote_branch_is_made_from_the_card_alone() =>
        Assert.Equal("sindri/crd_825498dd", OpenDraftPrBlock.BranchOf(BoardCardId.From("crd_825498dd")));

    [Theory]
    [InlineData(CallerClass.Service, true)]
    [InlineData(CallerClass.Human, false)]
    [InlineData(CallerClass.Session, false)]
    public void Only_a_person_or_an_agent_session_starts_a_workflow_that_has_the_step(CallerClass caller, bool refused)
    {
        var spec = GraphJson.Parse("""{"version":1,"name":"p","nodes":[{"id":"start","type":"manual","config":{}},{"id":"publish","type":"open_draft_pr","config":{"from":"build","card":"crd_1","title":"t"}}],"edges":[{"from":"start","to":"publish"}]}""").Value;

        var why = RunSkillStartGuard.Refusal(spec, caller, draft: false, static _ => false);

        Assert.Equal(refused, why is not null);
    }

    [Fact]
    public async Task A_test_run_of_the_host_composition_records_the_publish_and_calls_nothing()
    {
        var services = Composition.Compose(new ServiceCollection(), static _ => null, new FakeTimeProvider());
        _ = services.Replace(ServiceDescriptor.Singleton<IDraftPullPort>(_port));
        await using var provider = services.BuildServiceProvider();
        var block = Assert.IsType<OpenDraftPrBlock>(provider.GetRequiredService<GraphBlockRegistry>().Find(OpenDraftPrBlock.TypeName));

        var lines = GraphTestRecorder.Begin();
        try
        {
            var done = await block.Execute(BlockFakes.Context(Config()), Token);

            Assert.True(done.IsSuccess);
            Assert.Contains("would have: open a draft pull request for the card 'crd_1'", Assert.Single(lines), StringComparison.Ordinal);
            Assert.Empty(_port.Asked);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }

    private sealed class Recording : IDraftPullPort
    {
        public List<DraftPullAsk> Asked { get; } = [];

        public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken)
        {
            Asked.Add(ask);
            return ValueTask.FromResult(Results.Success(new DraftPullMade("https://github.com/acme/api/pull/7", 7, OpenDraftPrBlock.BranchOf(ask.Card), new string('a', 40), DraftPullMade.Opened)));
        }
    }
}
