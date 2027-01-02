using Aw.Sindri.Cli.Delegation;
using Aw.Sindri.Cli.Commands;

namespace Aw.Sindri.Tests.Commands;

/// <summary>Which program runs a command line: the small one a person starts, or the server beside it.</summary>
public sealed class CliRoutesTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("help", "Help")]
    [InlineData("--help", "Help")]
    [InlineData("-h", "Help")]
    [InlineData("mcp register --help", "Server")]
    [InlineData("mcp register -h", "Server")]
    [InlineData("mcp register", "Server")]
    [InlineData("mcp --help", "Server")]
    [InlineData("mcp register --apply --help", "Server")]
    [InlineData("", "Daemon")]
    [InlineData("--headless", "Daemon")]
    [InlineData("wf list --json", "Here")]
    [InlineData("wf run demo", "Here")]
    [InlineData("wf validate --slug demo", "Here")]
    [InlineData("wf validate graph.json", "Server")]
    [InlineData("status --json", "Here")]
    [InlineData("items --json", "Here")]
    [InlineData("todo note set x", "Server")]
    [InlineData("context search auth", "Here")]
    [InlineData("context eval backtest", "Here")]
    [InlineData("context eval run", "Server")]
    [InlineData("context pin set auth", "Server")]
    [InlineData("context page set home", "Server")]
    [InlineData("context page list", "Here")]
    [InlineData("index sync", "Here")]
    [InlineData("index connect github", "Server")]
    [InlineData("setup --apply", "Here")]
    [InlineData("setup", "Here")]
    [InlineData("repo add /work/demo", "Here")]
    [InlineData("repo status", "Server")]
    [InlineData("launch probe", "Here")]
    [InlineData("launch init", "Server")]
    [InlineData("profile set a.b c", "Server")]
    [InlineData("doctor", "Server")]
    [InlineData("restart", "Here")]
    [InlineData("workflow list", "Here")]
    [InlineData("frobnicate", "Here")]
    [InlineData("serve", "Daemon")]
    [InlineData("serve install-daemon --print", "Daemon")]
    [InlineData("scrub --staged", "Here")]
    [InlineData("gateway stdio", "Here")]
    [InlineData("gateway tokens", "Here")]
    [InlineData("wf switch r1 n1", "Here")]
    [InlineData("wf create w --file w.yaml", "Here")]
    [InlineData("profile approve", "Here")]
    [InlineData("profile validate", "Server")]
    [InlineData("remote connect box", "Server")]
    [InlineData("remote status", "Here")]
    [InlineData("session wrap", "Server")]
    [InlineData("session links x", "Here")]
    [InlineData("sandbox exec x", "Server")]
    [InlineData("sandbox denials", "Here")]
    [InlineData("library validate x", "Server")]
    [InlineData("library list", "Here")]
    [InlineData("index duplicates", "Server")]
    [InlineData("review readiness", "Server")]
    [InlineData("review receipt", "Here")]
    [InlineData("transcripts list", "Server")]
    [InlineData("onyx down --purge", "Server")]
    [InlineData("self-heal draft", "Server")]
    [InlineData("todos", "Here")]
    public void A_command_line_runs_in_the_program_that_has_its_code(string line, string expected)   // why: the enum is internal, so a public theory takes its name
    {
        var args = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(Enum.Parse<CliRoute>(expected), CliRoutes.Of(args));
    }
}
