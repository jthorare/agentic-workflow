namespace Aw.Sindri.Tests.PublicCheck;

[Collection(ProcessEnvironment.Name)]
public sealed class PublicCheckCommandTests : IDisposable
{
    private const string Board = "definition: 1\n" +
        "id: made-up\n" +
        "version: 1\n" +
        "columns: [To Do, Done]\n" +
        "stages:\n" +
        "  - { id: build, title: Build, column: To Do, workflow: stage-build, then: Done }\n" +
        "settings:\n" +
        "  repo: { type: repo, required: true }\n" +
        "  agent: { type: agent, default: none }";

    private const string Flow = "version: 1\n" +
        "name: Build a card\n" +
        "nodes:\n" +
        "  - id: start\n" +
        "    type: manual\n" +
        "    config: {}\n" +
        "  - id: build\n" +
        "    type: run_agent\n" +
        "    config:\n" +
        "      prompt: Build the card and report.\n" +
        "      repo: \"@board.repo@\"\n" +
        "      agent: \"@board.agent@\"\n" +
        "edges:\n" +
        "  - { from: start, to: build }";

    // Each planted item: the rule that must find it, and the text that must never be printed. Made-up secrets are joined here, so no scanner takes this file for one.
    private static readonly (int Rule, string Text)[] _planted =
    [
        (3, "https://tracker.example.com/x"), (3, "someone@mail.example.org"), (3, "KWJ-481"), (3, "0f8fad5b-d9cb-469f-a165-70867728950e"),
        (3, "C04AB12CD34"), (3, "@octoperson"), (3, "/Users/dev/secret-place"), (3, "intranet.corp"), (3, "10.20.30.40"),
        (3, "ghp" + "_AbCdEfGhIjKlMnOpQrStUvWxYz0123456789"), (3, "~/quux/notes"), (3, "prj_01HXAAAAAAAAAAAAAAAA"),
        (4, "quibbleco"), (4, "gizmoworks"), (4, "QZX-12"), (4, "WVU-99"), (4, "Ada Quorble"), (4, "quorble"), (4, "harbor"), (4, "Marmalade"),
        (4, "waiting-on-pangolin"), (4, "blorptech"), (4, "ZeppelinReview"), (4, "operation_nimbus"), (4, "wobble-api"), (4, "kettlebot"),
        (4, "flimflam"), (4, "snorkel-room"), (4, "dev-one"),
        (5, "frobnicator"), (5, "Quizzaciously"), (5, "xylograph"),
    ];

    private readonly PublicCheckWorld _world = new();
    private readonly string _folder;

    public PublicCheckCommandTests()
    {
        _folder = Path.Combine(_world.Root, "export");
        _world.Publish("docs/words.md", Board + "\n" + Flow + "\nCHANGES workflows yaml stage board md first version notes\n");
        PublicCheckWorld.Write(_folder, "board.yaml", Board);
        PublicCheckWorld.Write(_folder, "workflows/stage-build.yaml", Flow);
        PublicCheckWorld.Write(_folder, "CHANGES.md", "first version\n");
    }

    public void Dispose() => _world.Dispose();

    private Task<(int Exit, string Output)> Check(params string[] more) => _world.Run(["public", "check", _folder, "--repo", _world.Clone, .. more]);

    [Fact, Trait("Lane", "integration")]
    public async Task A_clean_made_up_board_passes()
    {
        var (exit, output) = await Check();

        Assert.True(exit == 0, output);
        Assert.Contains("0 findings", output, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Every_planted_private_item_is_found_by_its_rule_and_none_is_printed()
    {
        // one line per planted text, so a finding's line number says which was found
        PublicCheckWorld.Write(_folder, "CHANGES.md", string.Join('\n', _planted.Select(static p => "board " + p.Text)));

        var (exit, output) = await Check();

        Assert.Equal(1, exit);
        var missed = _planted.Select((p, at) => (p.Rule, p.Text, Row: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"CHANGES.md:{at + 1}: rule {p.Rule}:"))).Where(x => !output.Contains(x.Row, StringComparison.Ordinal)).Select(static x => (x.Rule, x.Text));
        Assert.Empty(missed);
        Assert.All(_planted, p => Assert.DoesNotContain(p.Text, output, StringComparison.OrdinalIgnoreCase));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_private_file_name_is_found_and_not_repeated()
    {
        PublicCheckWorld.Write(_folder, "workflows/quorble-triage.yaml", Flow);

        var (exit, output) = await Check();

        Assert.Equal(1, exit);
        Assert.DoesNotContain("quorble", output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("no profile")]
    [InlineData("no context store")]
    [InlineData("linear_team")]
    [InlineData("linear_member")]
    [InlineData("linear_label")]
    [InlineData("linear_state")]
    [InlineData("linear_workspace")]
    public async Task Names_that_can_not_be_known_are_exit_2_never_a_pass(string missing)
    {
        if (missing == "no profile")
        {
            File.Delete(Path.Combine(_world.Home, "profile", "profile.yaml"));
        }
        else if (missing == "no context store")
        {
            File.Delete(Path.Combine(_world.Home, "context", "context.db"));
        }
        else
        {
            _world.Lookups($"DELETE FROM {missing}");
        }

        var (exit, output) = await Check();

        Assert.Equal(2, exit);
        Assert.Contains("SND-PUBLIC-001", output, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Public_only_runs_without_the_private_names_and_says_so()
    {
        File.Delete(Path.Combine(_world.Home, "profile", "profile.yaml"));

        var (exit, output) = await Check("--public-only");

        Assert.Equal(0, exit);
        Assert.Contains("rule 4 (private names) did not run", output, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_clone_of_another_repo_is_no_word_list()
    {
        var (exit, _) = await _world.Run("public", "check", _folder, "--repo", _world.Work);

        Assert.Equal(2, exit);
    }
}
