using Aw.Sindri.Cli.Delegation;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// The verb table as Program runs it (#3727). It swaps the process's console, so it never runs beside another test.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class CommandLineTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;

    public CommandLineTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
    }

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _home.Dispose();
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("--help")]
    [InlineData("help")]
    [InlineData("-h")]
    public async Task The_usage_prints(string flag)
    {
        var code = await Run(flag);

        Assert.Equal((0, Usage.Text + "\n", string.Empty), (code, _out.ToString(), _error.ToString()));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_home.Path));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task Mcp_register_help_prints_its_flags(string flag)
    {
        var code = await Run("mcp", "register", flag);

        Assert.Equal((0, McpVerbs.Help, string.Empty), (code, _out.ToString(), _error.ToString()));
        Assert.All(["--repo NAME", "--providers LIST", "--apply", "--json", "-h, --help"], f => Assert.Contains("\n  " + f + " ", _out.ToString(), StringComparison.Ordinal));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_home.Path));   // no profile, provider CLI or launcher is read for it
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("--surface other")]
    [InlineData("--repo alpha --repo beta")]
    public async Task Gateway_rejects_invalid_arguments_before_reading_stdin(string flags)
    {
        var code = await Run(["gateway", "stdio", .. flags.Split(' ')]);
        Assert.Equal(2, code);
        Assert.Empty(_out.ToString());
        Assert.Contains(GatewayVerbs.Usage, _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Wf_list_with_serve_down_says_so_and_leaves_the_home_as_it_was()
    {
        var code = await Run("wf", "list", "--json");

        Assert.Equal(1, code);   // no endpoint file in the home: not running
        Assert.StartsWith("SND-API-001 ", _error.ToString(), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_home.Path));
    }

    /// <summary>One command line per verb family that the command line runs itself.</summary>
    public static TheoryData<string> OwnVerbs => [
        "status", "status --follow", "stop", "views rebuild --no-start", "handoff", "open", "ledger",
        "queue", "items", "item add title", "project list", "projects", "connections", "memories", "resources", "toolkits",
        "requests", "decisions", "decide r1 yes", "needs-you", "services", "jobs", "index embed", "index status",
        "agents", "skills", "code-index status", "library sync", "digest", "setup", "setup --apply", "todos", "proposals", "restart", "linear show A-1", "session links x", "sandbox denials", "review receipt", "workflow complete r1", "takeover r1 n1", "profile approve", "repo add /nowhere", "repo onboard",
        "launch probe", "launch picks",
        "context sources sync", "context map build", "context map refresh", "context show x", "context eval backtest",
        "context filemap accept l1", "context page list", "context search words", "context subgraph x", "context code x",
        "context lenses", "context map whole", "context map", "context query words",
        "wf create w --template t", "wf edit w --base 1 --ops []", "wf activate w", "wf pause w", "wf delete w",
        "wf validate --slug w", "wf run w", "wf cancel r1", "wf rerun r1", "wf seen r1", "wf clear-notes", "wf takeover r1 n1",
        "wf handback r1 n1", "wf list", "wf blocks", "wf docs", "wf show w", "wf runs w", "wf run-show r1", "wf wait r1 --timeout 1s", "answer r1 yes"];

    /// <summary>Serve is down and a start fails at once, so each verb ends by itself: none throws, and none is an unknown command.</summary>
    [Theory, Trait("Lane", "integration")]
    [MemberData(nameof(OwnVerbs))]
    public async Task A_verb_of_the_command_line_ends_with_an_answer_while_serve_is_down(string line)
    {
        var args = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(CliRoute.Here, CliRoutes.Of(args));

        _ = await SindriProgram.Run(args, Environment, TimeProvider.System,
            cli: static services => services with { Launcher = FakeControlPlaneLauncher.ExitingWith("SND-CLI-002 no serve in this test") });

        Assert.DoesNotContain("is not a sindri command", _error.ToString(), StringComparison.Ordinal);
        Assert.NotEqual(0, _error.ToString().Length + _out.ToString().Length);
    }

    /// <summary>The marks reach the server through the hand-over, so the verb that only a person runs still refuses a session.</summary>
    [Theory, Trait("Lane", "integration")]
    [InlineData("AW_SINDRI_LAUNCH", "LCH-0123456789abcdef0123456789abcdef")]
    [InlineData("AW_SINDRI_ONEOFF", "1")]
    public async Task A_handed_over_verb_still_refuses_a_session(string mark, string value)
    {
        var code = await SindriProgram.Run(["remote", "connect", "someone@example.invalid"], name => name == mark ? value : Environment(name), TimeProvider.System);

        Assert.NotEqual(0, code);
        Assert.StartsWith("SND-AUTH-002 ", _error.ToString(), StringComparison.Ordinal);
    }

    private string? Environment(string name) => name switch { "AW_SINDRI_HOME" => _home.Path, _ => null };

    private Task<int> Run(params string[] args) => SindriProgram.Run(args, Environment, TimeProvider.System);
}
