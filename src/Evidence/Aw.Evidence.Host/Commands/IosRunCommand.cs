using Aw.Evidence.Core.Ios;
using Aw.Evidence.Features.IosRun;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Evidence.Host.Commands;

/// <summary>
/// The 'ios-run' command: binds its arguments, calls IosRun and prints the summary exactly as it was written to summary.json (and nothing else) on stdout.
/// Exit 0 only when every frame was captured, broke no layout rule and is unchanged or looks right; 2 when a frame failed, 1 refused, 4 errored, 75 when a lock
/// stayed busy (no summary then). A refusal or an error also puts its AW-EVIDENCE line on stderr.
/// </summary>
internal static class IosRunCommand
{
    internal const string Name = "ios-run";
    internal const string Shape =
        "ios-run <screens.json> <run-dir> [--repo dir] [--device name] [--app-build sha] [--poses closed,open] [--looks light,light-large,dark,dark-large] [--screens a,b] [--lock-timeout s]";

    private static readonly CliSpec _spec = new(2, ["--repo", "--device", "--app-build", "--poses", "--looks", "--screens", CliArguments.LockTimeoutFlag], []);

    internal static async Task<int> Run(IReadOnlyList<string> args, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (CliArguments.Parse(args, _spec) is not { } a || a.LockTimeout() is not { } timeout || IosPoses.Parse(a.Value("--poses")) is not { } poses)
        {
            return CommandOutput.Usage(Shape);
        }

        if (IosLooks.Parse(a.Value("--looks")) is not { } looks)
        {
            return CommandOutput.Usage(Shape);
        }

        var request = new IosRunRequest(
            Path.GetFullPath(a[0]),
            Path.GetFullPath(a[1]),
            a.PathValue("--repo") ?? Directory.GetCurrentDirectory(),
            timeout,
            poses,
            looks,
            a.Value("--device"),
            a.Value("--app-build"),
            a.Value("--screens")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var service = services.GetRequiredService<IService<IosRunRequest, IosRunResponse>>();
        var result = await service.Handle(request, cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            return CommandOutput.Error(result.Error);
        }

        var summary = result.Value.Summary;
        return CommandOutput.Summary(result.Value.Document, summary.Refusal ?? summary.Error, summary.ExitCode());
    }
}
