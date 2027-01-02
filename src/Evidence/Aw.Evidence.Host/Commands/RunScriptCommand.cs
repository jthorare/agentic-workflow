using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Evidence.Core.Runs;
using Aw.Evidence.Features.RunScript;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Evidence.Host.Commands;

/// <summary>The 'run' command: binds its arguments, calls RunScript and prints the summary (exit 2 when a step failed or broke; with a pack for Sindri also when the screen looks wrong, and 4 when nothing judged it).</summary>
internal static partial class RunScriptCommand
{
    internal const string Name = "run";
    internal const string Shape =
        "run <script.json> <run-dir> [--baseline png | --baseline-if-exists png] " +
        "[--app-build sha] [--fixtures id] [--cache verdict-cache.json] [--at base|head] " +
        "[--host url] [--allow-preview-host] [--allow-writes] [--lock-timeout s] [--sindri-pack out-dir --baseline-key key]";

    private static readonly CliSpec _spec = new(
        2,
        ["--baseline", "--baseline-if-exists", "--sindri-pack", "--baseline-key", "--app-build", "--fixtures", "--cache", "--host", "--at",
            CliArguments.LockTimeoutFlag],
        ["--allow-preview-host", "--allow-writes"]);

    internal static async Task<int> Run(IReadOnlyList<string> args, IServiceProvider services, JsonSerializerOptions json, CancellationToken cancellationToken)
    {
        if (CliArguments.Parse(args, _spec) is not { } a || a.LockTimeout() is not { } timeout || !AtFlag.TryParse(a.Value("--at"), out var at)
            || !TryBaseline(a, out var baseline) || !TryPack(a, out var pack))
        {
            return CommandOutput.Usage(Shape);
        }

        var host = a.Value("--host");
        if (BugfixPreflight.Applies)
        {
            (var ready, host) = await BugfixPreflight.CheckAsync(host, services, cancellationToken).ConfigureAwait(false);
            if (!ready)
            {
                return CommandOutput.Refused;
            }
        }

        var request = new RunScriptRequest(
            Path.GetFullPath(a[0]), Path.GetFullPath(a[1]), timeout,
            baseline, a.Value("--app-build"), a.Value("--fixtures"),
            a.PathValue("--cache"), host, a.Has("--allow-preview-host"), a.Has("--allow-writes"), at)
        {
            BaselineMayBeMissing = a.Value("--baseline-if-exists") is not null,
            SindriPack = pack,
        };
        var service = services.GetRequiredService<IService<RunScriptRequest, RunScriptResponse>>();
        var result = await service.Handle(request, cancellationToken).ConfigureAwait(false);
        return result.IsError
            ? CommandOutput.Error(result.Error)
            : CommandOutput.Json(result.Value.Summary, json, pack is null ? Exit(result.Value.Passed) : PackExit(result.Value.Summary));
    }

    // the picture to compare with; false when both flags name one
    private static bool TryBaseline(CliArguments a, out string? baseline)
    {
        var (must, may) = (a.PathValue("--baseline"), a.PathValue("--baseline-if-exists"));
        baseline = must ?? may;
        return must is null || may is null;
    }

    private static int Exit(bool passed) => passed ? CommandOutput.Ok : CommandOutput.CheckFailed;

    // why 4 for a screen nobody judged: Sindri reads 2 as the change's fault, and a judge that is away is not
    private static int PackExit(RunSummary summary) => summary.VisualNotJudged() ? CommandOutput.RunErrored : Exit(summary.VisualRedesignPassed());

    // false for half a pair, a name that can't name a file, or a pack outside a run of Sindri's, which says what the pack is about
    private static bool TryPack(CliArguments a, out SindriPackTarget? pack)
    {
        pack = null;
        if (a.PathValue("--sindri-pack") is not { } folder)
        {
            return a.Value("--baseline-key") is null;
        }

        if (a.Value("--baseline-key") is not { } key || !Key.IsMatch(key)
            || Environment.GetEnvironmentVariable("SINDRI_PROOF_CARD") is not { Length: > 0 } card
            || Environment.GetEnvironmentVariable("SINDRI_PROOF_HEAD") is not { Length: > 0 } head)
        {
            return false;
        }

        pack = new SindriPackTarget(folder, key, card, head);
        return true;
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,79}\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Key { get; }
}
