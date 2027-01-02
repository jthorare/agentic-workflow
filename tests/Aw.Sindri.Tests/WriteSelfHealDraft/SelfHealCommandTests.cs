using Aw.Sindri.Tests.Commands;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Scrub;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

/// <summary>'sindri self-heal draft' as Program dispatches it, on the real container: standard input in, the draft under $AW_STATE_DIR/self-heal/drafts/, no control plane.</summary>
[Collection(ProcessEnvironment.Name)]
public sealed class SelfHealCommandTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly TempHome _state = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;
    private readonly TextReader _consoleIn = Console.In;

    public SelfHealCommandTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
    }

    private string Drafts => Path.Combine(_state.Path, "self-heal", "drafts");

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        Console.SetIn(_consoleIn);
        _home.Dispose();
        _state.Dispose();
    }

    private string? Environment(string name) => name switch { "AW_SINDRI_HOME" => _home.Path, "AW_STATE_DIR" => _state.Path, _ => null };

    private Task<int> Run(string stdin, params string[] args)
    {
        Console.SetIn(new StringReader(stdin));
        return SindriProgram.Run(args, Environment, TimeProvider.System);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Draft_writes_the_scrubbed_failure_under_the_state_dir_and_prints_its_path()
    {
        var code = await Run($"SND-VIEW-001 views stalled\nkey={ScrubFixtures.Secret}\n", "self-heal", "draft");

        Assert.True(code == 0, _error.ToString());
        var file = Assert.Single(Directory.GetFiles(Drafts));
        Assert.Matches("^[0-9a-f]{64}\\.md\\z", Path.GetFileName(file));
        Assert.DoesNotContain(ScrubFixtures.Secret, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal($"draft written: {file}\n", _out.ToString());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task An_expected_refusal_writes_no_draft_and_exits_0()
    {
        var code = await Run("SND-AUTH-002 refused for an agent session\n", "self-heal", "draft");

        Assert.Equal(0, code);
        Assert.False(Directory.Exists(Drafts) && Directory.EnumerateFiles(Drafts).Any());
        Assert.Equal("no draft: SND-AUTH-002 is an expected refusal, not a fault\n", _out.ToString());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Json_prints_the_response()
    {
        var code = await Run("SND-VIEW-001 views stalled\n", "self-heal", "draft", "--json");

        Assert.Equal(0, code);
        Assert.Matches("\"created\":\\s*true", _out.ToString());
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("self-heal")]
    [InlineData("self-heal", "draft", "--bogus")]
    public async Task Other_words_are_usage_exit_2(params string[] args)
    {
        var code = await Run("x", args);

        Assert.Equal(2, code);
        Assert.Contains("self-heal draft [--json]", _error.ToString(), StringComparison.Ordinal);
    }
}
