using Aw.Kernel.Services;
using Aw.Scrub;
using Aw.Sindri.Features.OnboardRepo;
using Aw.Sindri.Host.Scrub;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>The real scan and hook slot over the server's git runner and the built-in redaction patterns.</summary>
internal static class ScrubRig
{
    internal static IService<ScrubRequest, ScrubResponse> Service() => new ScrubEngine(Git).Service;

    internal static ScrubHooks HookPorts() => new(new ScrubEngine(Git));

    internal static PreCommitRepoHooks Hooks() => new(HookPorts(), HookPorts());

    internal static ScrubPushScan Pushed() => new(new ScrubEngine(Git));

    /// <summary>Runs git as Composition does for the server.</summary>
    internal static async Task<ScrubGitRun> Git(string repository, string[] arguments, CancellationToken cancellationToken)
    {
        var run = await GitProcess.Run(repository, arguments, cancellationToken);
        return new ScrubGitRun(run.Exit, run.Output, run.Error);
    }
}
