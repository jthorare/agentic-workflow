using Aw.Evidence.Core.Settings;
using Aw.Evidence.Features.Doctor;
using Aw.Evidence.Features.RunScript;
using Aw.Evidence.Host.Commands;
using Aw.Evidence.Testing;
using Aw.Kernel;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Evidence.Tests.Cli;

[Collection(ConsoleCapture.Name)]
public sealed class BugfixPreflightTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Bugfix_retries_without_driving_a_browser_until_the_named_stack_is_ready_then_uses_its_host_once()
    {
        const string worktreeKey = "UI_EVIDENCE_WORKTREE";
        const string skillKey = "AW_RESULT_SKILL";
        var previousTree = Environment.GetEnvironmentVariable(worktreeKey);
        var previousSkill = Environment.GetEnvironmentVariable(skillKey);
        var tree = Directory.GetCurrentDirectory();
        var (settings, probe) = ReadyStackWithoutTitle(tree);
        var files = new InMemoryRunFiles();
        var browser = new RecordingRunner();
        await using var services = new ServiceCollection()
            .AddSingleton<IEvidenceSettings>(settings)
            .AddSingleton<IService<DoctorRequest, DoctorResponse>>(new DoctorService(probe, settings, files))
            .AddSingleton<IService<RunScriptRequest, RunScriptResponse>>(browser)
            .BuildServiceProvider();

        Task<int> Run() => RunScriptCommand.Run(["check.json", "run-1", "--app-build", "abc123"], services, TestJson.Options, TestContext.Current.CancellationToken);

        try
        {
            Environment.SetEnvironmentVariable(worktreeKey, tree);
            Environment.SetEnvironmentVariable(skillKey, "bugFixOrchestrator");
            Assert.Equal(1, await Run()); // no slot
            _ = files.With($"{tree}/.stack-slot.env", TestJson.Utf8("STACK_SLOT=2\n"));
            Assert.Equal(1, await Run()); // no configured title
            settings.AppTitle = "App";
            probe.Title = "Another app";
            Assert.Equal(1, await Run());
            probe.Title = "App";
            probe.ListenerDirectories[3020] = $"{tree}-other";
            Assert.Equal(1, await Run());
            Assert.Empty(browser.Hosts);

            probe.ListenerDirectories[3020] = tree;
            Assert.Equal(0, await Run());
            Assert.Equal("http://localhost:3020", Assert.Single(browser.Hosts));
        }
        finally
        {
            Environment.SetEnvironmentVariable(worktreeKey, previousTree);
            Environment.SetEnvironmentVariable(skillKey, previousSkill);
        }
    }

    private static (FakeEvidenceSettings Settings, FakeStackProbe Probe) ReadyStackWithoutTitle(string tree)
    {
        var settings = new FakeEvidenceSettings
        {
            ApiPort = 5002,
            Slots = new SlotSettings(".stack-slot.env", "STACK_SLOT", Count: 3, PortStep: 10, Database: "app_{slot}"),
        };
        var probe = new FakeStackProbe();
        _ = probe.Databases.Add("app_2");
        _ = probe.OpenPorts.Add("localhost:5022");
        probe.ListenerDirectories[3020] = tree;
        probe.ListenerDirectories[5022] = tree;
        return (settings, probe);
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
