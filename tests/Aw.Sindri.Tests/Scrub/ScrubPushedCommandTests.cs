using Aw.Sindri.Client;
using Aw.Sindri.Tests.Commands;
using Aw.Sindri.Cli.Commands;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Scrub;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>'sindri scrub --pushed' as Program dispatches it, over a recording service: what it passes on, the exit codes and the help line (issue 5377).</summary>
[Collection(ProcessEnvironment.Name)]
public sealed class ScrubPushedCommandTests : IDisposable
{
    private const string Sha = "1234567890123456789012345678901234567890";

    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;

    public ScrubPushedCommandTests()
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

    [Fact, Trait("Lane", "integration")]
    public async Task Pushed_passes_every_ref_on_and_exits_0_when_nothing_is_found()
    {
        var service = new Recorder(new ScrubResponse("No secrets in the pushed commits.\n"));

        var code = await Run(service, "scrub", "--pushed", Sha + ":" + Sha, Sha);

        Assert.Equal(0, code);
        Assert.Equal(ScrubMode.Pushed, service.Seen?.Mode);
        Assert.Equal([Sha + ":" + Sha, Sha], service.Seen?.Pushed);
        Assert.Null(service.Seen?.Repo);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("SND-SCRUB-007", 1)]
    [InlineData("SND-SCRUB-008", 2)]
    public async Task A_refusal_prints_its_code_and_never_exits_0(string code, int expected)
    {
        var error = ScrubErrors.All.Single(e => e.Code == code).With("details");

        var exit = await Run(new Recorder(error), "scrub", "--pushed", Sha);

        Assert.Equal(expected, exit);
        Assert.StartsWith(code + " ", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Pushed_with_no_ref_is_a_usage_error_that_names_the_flag()
    {
        var service = new Recorder(new ScrubResponse("x"));

        var code = await Run(service, "scrub", "--pushed");

        Assert.Equal(2, code);
        Assert.StartsWith("SND-CLI-001 ", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("--pushed <sha>", _error.ToString(), StringComparison.Ordinal);
        Assert.Null(service.Seen);
    }

    [Fact, Trait("Lane", "unit")]
    public void Help_lists_the_pushed_form_and_its_refusals()
    {
        var line = Assert.Single(Usage.Text.Split('\n'), static l => l.TrimStart().StartsWith("sindri scrub ", StringComparison.Ordinal));

        Assert.Contains("--pushed <sha>[:<remote sha>]...", line, StringComparison.Ordinal);
        Assert.Contains("SND-SCRUB-007", line, StringComparison.Ordinal);
        Assert.Contains("SND-SCRUB-008", line, StringComparison.Ordinal);
    }

    // why not through CommandTable: it runs the real scan, whose --install-pre-commit writes the hook of the repo the tests run in
    private static Task<int> Run(Recorder service, params string[] args) =>
        new ScrubCommand(service, new Output(Console.Out, Console.Error, SliceHarness.Json), Console.In).Run(args[1..], CancellationToken.None);

    private sealed class Recorder(Result<ScrubResponse> answer) : IService<ScrubRequest, ScrubResponse>
    {
        public ScrubRequest? Seen { get; private set; }

        public ValueTask<Result<ScrubResponse>> Handle(ScrubRequest request, CancellationToken cancellationToken)
        {
            Seen = request;
            return ValueTask.FromResult(answer);
        }
    }
}
