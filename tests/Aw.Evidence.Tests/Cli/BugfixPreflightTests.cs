using Aw.Evidence.Core.Settings;
using Aw.Evidence.Core.Stack;
using Aw.Evidence.Features.Doctor;
using Aw.Evidence.Features.RunScript;
using Aw.Evidence.Host.Commands;
using Aw.Evidence.Testing;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Evidence.Tests.Cli;

[Collection(ConsoleCapture.Name)]
[Lane(TestLane.Integration)]
public sealed class BugfixPreflightTests : IDisposable
{
    private const string WorktreeKey = "UI_EVIDENCE_WORKTREE";
    private const string SkillKey = "AW_RESULT_SKILL";

    private readonly string? _previousTree = Environment.GetEnvironmentVariable(WorktreeKey);
    private readonly string? _previousSkill = Environment.GetEnvironmentVariable(SkillKey);
    private readonly string _tree = Directory.GetCurrentDirectory();
    private readonly FakeEvidenceSettings _settings = new() { ApiPort = 5002 };
    private readonly FakeStackProbe _probe = new();
    private readonly InMemoryRunFiles _files = new();
    private readonly RecordingRunner _browser = new();
    private readonly ServiceProvider _services;

    public BugfixPreflightTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IEvidenceSettings>(_settings)
            .AddSingleton<IStackProbe>(_probe)
            .AddSingleton<IService<DoctorRequest, DoctorResponse>>(new DoctorService(_probe, _settings, _files))
            .AddSingleton<IService<RunScriptRequest, RunScriptResponse>>(_browser)
            .BuildServiceProvider();
        Environment.SetEnvironmentVariable(SkillKey, "bugFixOrchestrator");
        Environment.SetEnvironmentVariable(WorktreeKey, _tree);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(WorktreeKey, _previousTree);
        Environment.SetEnvironmentVariable(SkillKey, _previousSkill);
        _services.Dispose();
    }

    [Fact]
    public async Task Bugfix_retries_without_driving_a_browser_until_the_named_stack_is_ready_then_uses_its_host_once()
    {
        ConfigureReadySlot();
        await AssertBlocked("does not exist");
        _ = _files.With($"{_tree}/.stack-slot.env", []);
        await AssertBlocked("has no STACK_SLOT");
        _ = _files.With($"{_tree}/.stack-slot.env", TestJson.Utf8("STACK_SLOT=2\n"));
        await AssertBlocked("the app title is not set");
        _settings.AppTitle = "App";
        _probe.Title = "Another app";
        await AssertBlocked("does not look like this app");
        _probe.Title = "App";
        _probe.ListenerDirectories[3020] = $"{_tree}-other";
        await AssertBlocked("foreign stack");
        _probe.ListenerDirectories[3020] = _tree;

        Assert.Equal(0, (await Run()).Exit);
        Assert.Equal("http://localhost:3020", Assert.Single(_browser.Hosts));
    }

    [Theory]
    [InlineData(null, "UI_EVIDENCE_WORKTREE")]
    [InlineData("relative/tree", "UI_EVIDENCE_WORKTREE")]
    [InlineData("/another/checkout", "is not the checkout this run is in")]
    public async Task Bugfix_refuses_a_worktree_that_is_not_the_one_it_runs_in(string? named, string reason)
    {
        ConfigureReadySlot();
        Environment.SetEnvironmentVariable(WorktreeKey, named);

        await AssertBlocked(reason);
    }

    [Fact]
    public async Task Bugfix_refuses_a_host_other_than_the_slots()
    {
        ConfigureReadySlot();
        _settings.AppTitle = "App";
        _ = _files.With($"{_tree}/.stack-slot.env", TestJson.Utf8("STACK_SLOT=2\n"));

        var (exit, error) = await Run("--host", "http://localhost:3000");

        Assert.Equal(1, exit);
        Assert.Contains("http://localhost:3020", error, StringComparison.Ordinal);
        Assert.Empty(_browser.Hosts);
    }

    [Fact]
    public async Task A_run_outside_a_bugfix_keeps_the_given_host_and_needs_no_stack()
    {
        Environment.SetEnvironmentVariable(SkillKey, value: null);

        Assert.Equal(0, (await Run()).Exit);
        Assert.Null(Assert.Single(_browser.Hosts));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/")]
    [InlineData("")]
    public async Task A_repo_without_slots_runs_on_the_main_stack(string? served)
    {
        if (served is not null)
        {
            _probe.ListenerDirectories[3000] = served.Length == 0 ? _tree : served;
        }

        Assert.Equal(0, (await Run()).Exit);
        Assert.Null(Assert.Single(_browser.Hosts));
        Assert.Null(WorktreeArgument.Resolve(_settings));
    }

    [Fact]
    public async Task A_repo_without_slots_refuses_a_main_stack_served_from_another_checkout()
    {
        _probe.ListenerDirectories[3000] = "/another/checkout";

        await AssertBlocked("foreign stack");
    }

    private void ConfigureReadySlot()
    {
        _settings.Slots = new SlotSettings(".stack-slot.env", "STACK_SLOT", Count: 3, PortStep: 10, Database: "app_{slot}");
        _ = _probe.Databases.Add("app_2");
        _ = _probe.OpenPorts.Add("localhost:5022");
        _probe.ListenerDirectories[3020] = _tree;
        _probe.ListenerDirectories[5022] = _tree;
    }

    private async Task AssertBlocked(string reason)
    {
        var (exit, error) = await Run();

        Assert.Equal(1, exit);
        Assert.Contains("preflight blocked", error, StringComparison.Ordinal);
        Assert.Contains(reason, error, StringComparison.Ordinal);
        Assert.Empty(_browser.Hosts);
    }

    private async Task<(int Exit, string Error)> Run(params string[] extra)
    {
        var previous = Console.Error;
        using var error = new StringWriter();
        using var output = new StringWriter();
        var previousOut = Console.Out;
        Console.SetError(error);
        Console.SetOut(output);
        try
        {
            string[] args = ["check.json", "run-1", "--app-build", "abc123", .. extra];
            var exit = await RunScriptCommand.Run(args, _services, TestJson.Options, TestContext.Current.CancellationToken);
            return (exit, error.ToString());
        }
        finally
        {
            Console.SetError(previous);
            Console.SetOut(previousOut);
        }
    }

    private sealed class RecordingRunner : IService<RunScriptRequest, RunScriptResponse>
    {
        internal List<string?> Hosts { get; } = [];

        public ValueTask<Result<RunScriptResponse>> Handle(RunScriptRequest request, CancellationToken cancellationToken)
        {
            Hosts.Add(request.Host);
            return ValueTask.FromResult<Result<RunScriptResponse>>(new RunScriptResponse(A.RunSummary().Build(), Passed: true));
        }
    }
}
