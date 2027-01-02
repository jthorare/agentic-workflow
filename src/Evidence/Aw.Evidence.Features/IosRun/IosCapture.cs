using System.Globalization;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Ios;
using Aw.Kernel;

namespace Aw.Evidence.Features.IosRun;

/// <summary>
/// Runs the repo's capture program: 'prepare' once (build, start and install; the last line it prints names the simulator), then per pose 'pose closed|open' and
/// 'shoot &lt;screen&gt; &lt;png&gt; &lt;tree.json&gt;' for each screen, and 'done' at the end, also after a failure. The phone is folded once per pose, not once per screen. Exit 2 of a
/// shoot says the app didn't show the screen, which is that frame's problem; any other failure is the run's error.
/// </summary>
internal sealed class IosCapture(IDesktopCommands commands, IScratchDirectories scratch, IRunFiles files)
{
    private const int NotShown = 2;

    internal async ValueTask<Result<IosCaptured>> RunAsync(IosPlan plan, CancellationToken cancellationToken)
    {
        var state = scratch.Create("aw-ios-");
        if (state.IsError)
        {
            return state.Error;
        }

        try
        {
            return await CaptureAsync(new Program(commands, plan, state.Value), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = await new Program(commands, plan, state.Value).CallAsync(["done"], CancellationToken.None).ConfigureAwait(false);
            scratch.Remove(state.Value);
        }
    }

    private async ValueTask<Result<IosCaptured>> CaptureAsync(Program program, CancellationToken cancellationToken)
    {
        var plan = program.Plan;
        string[] device = plan.Request.Device is { } name ? ["--device", name] : [];
        var prepared = await program.MustAsync(["prepare", .. device], cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        Dictionary<string, string> problems = new(StringComparer.Ordinal);
        foreach (var pose in plan.Request.Poses.Where(p => plan.In(p).Any()))
        {
            var shot = await ShootPoseAsync(program, pose, problems, cancellationToken).ConfigureAwait(false);
            if (shot.IsError)
            {
                return shot.Error;
            }
        }

        var said = prepared.Value.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new IosCaptured(said.Length > 0 ? said[^1] : string.Empty, problems);
    }

    private async ValueTask<Result<Unit>> ShootPoseAsync(
        Program program,
        IosPose pose,
        Dictionary<string, string> problems,
        CancellationToken cancellationToken)
    {
        var posed = await program.MustAsync(["pose", IosPoses.NameOf(pose)], cancellationToken).ConfigureAwait(false);
        if (posed.IsError)
        {
            return posed.Error;
        }

        foreach (var screen in program.Plan.In(pose))
        {
            var runDirectory = program.Plan.Request.RunDirectory;
            var paths = IosFrameFiles.For(runDirectory, screen.Name, pose);
            var ready = await EmptiedAsync(IosFrameFiles.FolderOf(runDirectory, screen.Name, pose), paths, cancellationToken).ConfigureAwait(false);
            if (ready.IsError)
            {
                return ready.Error;
            }

            string[] line = ["shoot", screen.Name, paths.Frame, paths.Tree];
            var shot = await program.CallAsync(line, cancellationToken).ConfigureAwait(false);
            if (shot.IsSuccess && shot.Value.ExitCode == NotShown)
            {
                problems[IosFrameFiles.NameOf(screen.Name, pose)] = LastLine(shot.Value.StandardError);
            }
            else if (Program.Failure(line, shot) is { } failure)
            {
                return failure;
            }
        }

        return Unit.Value;
    }

    // A frame of an earlier run in the same directory must never be judged as this run's.
    private async ValueTask<Result<Unit>> EmptiedAsync(string folder, IosFrameFiles paths, CancellationToken cancellationToken)
    {
        var made = await files.CreateDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);
        foreach (var path in new[] { paths.Frame, paths.Tree })
        {
            made = made.IsError ? made : await files.DeleteAsync(path, cancellationToken).ConfigureAwait(false);
        }

        return made;
    }

    private static string LastLine(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length > 0 ? lines[^1] : "the app didn't show the screen";
    }

    private sealed class Program(IDesktopCommands commands, IosPlan plan, string state)
    {
        // why: IosRunService holds the heavy-job and simulator locks for this run, so 'prepare' must not wait for either, and 'done' closes the simulator.
        private readonly Dictionary<string, string> _environment = new(StringComparer.Ordinal)
        {
            ["AW_IOS_CAPTURE_DIR"] = state,
            ["AW_HEAVY_LOCK_HELD"] = "1",
            ["AW_IOS_SIM_LOCK_HELD"] = "1",
        };

        internal IosPlan Plan { get; } = plan;

        internal ValueTask<Result<CommandResult>> CallAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            commands.RunAsync(
                new CommandSpec(
                    [.. Plan.Manifest.Capture, .. arguments],
                    Plan.Request.Repo,
                    _environment,
                    TimeSpan.FromSeconds(Plan.Manifest.TimeoutSeconds ?? IosManifest.DefaultTimeoutSeconds)),
                cancellationToken);

        internal async ValueTask<Result<CommandResult>> MustAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            var ran = await CallAsync(arguments, cancellationToken).ConfigureAwait(false);
            return Failure(arguments, ran) is { } failure ? failure : ran;
        }

        internal static Error? Failure(IReadOnlyList<string> arguments, Result<CommandResult> ran)
        {
            var what = $"capture {string.Join(' ', arguments.Take(2))}";
            if (ran.IsError)
            {
                return EvidenceErrors.RunFailed.With($"{what}: {ran.Error.Message}");
            }

            return ran.Value.ExitCode == 0
                ? null
                : EvidenceErrors.RunFailed.With(
                    string.Create(CultureInfo.InvariantCulture, $"{what} exited {ran.Value.ExitCode}: {LastLine(ran.Value.StandardError)}"));
        }
    }
}
