using System.Globalization;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Ios;
using Aw.Kernel;

namespace Aw.Evidence.Features.IosRun;

/// <summary>
/// Runs the repo's capture program: 'prepare' once (build, start and install; the last line it prints names the simulator), then per pose 'pose closed|open', per
/// look 'look &lt;name&gt;', and 'show &lt;screen&gt; [--keyboard &lt;box&gt;]' and 'picture &lt;png&gt; &lt;tree.json&gt;' for each screen. The phone is folded once per pose, not once per screen.
/// After that come the screens that are folded while they show: 'show &lt;screen&gt; --type &lt;box&gt; &lt;draft&gt;' closed, then a picture open and one closed again. 'done' ends it, also
/// after a failure. Exit 2 of 'show' or 'picture' says the app didn't show the screen, which is that frame's problem; any other failure is the run's error.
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
        foreach (var step in Steps(plan))
        {
            var taken = await TakeAsync(program, step, problems, cancellationToken).ConfigureAwait(false);
            if (taken.IsError)
            {
                return taken.Error;
            }
        }

        var said = prepared.Value.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new IosCaptured(said.Length > 0 ? said[^1] : string.Empty, problems);
    }

    // What the phone is told, in order. A step with a frame takes it after its lines; a step without one only brings the phone there.
    private static IEnumerable<Step> Steps(IosPlan plan)
    {
        var resting = plan.Frames.Where(static f => f.Screen.Fold is null);
        foreach (var pose in resting.GroupBy(static f => f.Pose).OrderBy(static g => g.Key))
        {
            yield return new(["pose", IosPoses.NameOf(pose.Key)]);
            foreach (var look in pose.GroupBy(static f => f.Look).OrderBy(static g => g.Key))
            {
                yield return new(["look", IosLooks.NameOf(look.Key)]);
                foreach (var shot in look)
                {
                    string[] keyboard = shot.Screen.Keyboard is { } box ? ["--keyboard", box] : [];
                    yield return new(["show", shot.Screen.Fixture, .. keyboard], [shot], Pictures: shot);
                }
            }
        }

        foreach (var folded in plan.Frames.Where(static f => f.Screen.Fold is not null).GroupBy(static f => (f.Screen, f.Look)))
        {
            var (screen, look) = folded.Key;
            var fold = screen.Fold!;   // why: only frames with a fold are grouped
            IosShot[] shots = [.. folded];
            yield return new(["pose", "closed"]);
            yield return new(["look", IosLooks.NameOf(look)]);
            yield return new(["show", screen.Fixture, "--type", fold.Box, fold.Draft], shots);
            foreach (var pose in new[] { IosPose.Open, IosPose.Closed })
            {
                yield return new(["pose", IosPoses.NameOf(pose)], Pictures: Array.Find(shots, s => s.Pose == pose));
            }
        }
    }

    private async ValueTask<Result<Unit>> TakeAsync(Program program, Step step, Dictionary<string, string> problems, CancellationToken cancellationToken)
    {
        foreach (var shot in step.For ?? [])
        {
            var ready = await EmptiedAsync(program.Plan.Request.RunDirectory, shot, cancellationToken).ConfigureAwait(false);
            if (ready.IsError)
            {
                return ready.Error;
            }
        }

        if (await CallAsync(program, step.Line, step.For ?? [], problems, cancellationToken).ConfigureAwait(false) is { } failure)
        {
            return failure;
        }

        if (step.Pictures is { } taken && !problems.ContainsKey(taken.Name))
        {
            var paths = IosFrameFiles.For(program.Plan.Request.RunDirectory, taken);
            string[] line = ["picture", paths.Frame, paths.Tree];
            return await CallAsync(program, line, [taken], problems, cancellationToken).ConfigureAwait(false) is { } lost ? lost : Unit.Value;
        }

        return Unit.Value;
    }

    // Exit 2 is the problem of the frames the call is for; the error is what ends the run.
    private static async ValueTask<Error?> CallAsync(
        Program program,
        IReadOnlyList<string> line,
        IReadOnlyList<IosShot> shots,
        Dictionary<string, string> problems,
        CancellationToken cancellationToken)
    {
        var ran = await program.CallAsync(line, cancellationToken).ConfigureAwait(false);
        if (shots.Count == 0 || !ran.IsSuccess || ran.Value.ExitCode != NotShown)
        {
            return Program.Failure(line, ran);
        }

        foreach (var shot in shots)
        {
            problems[shot.Name] = LastLine(ran.Value.StandardError);
        }

        return null;
    }

    // A frame of an earlier run in the same directory must never be judged as this run's.
    private async ValueTask<Result<Unit>> EmptiedAsync(string runDirectory, IosShot shot, CancellationToken cancellationToken)
    {
        var paths = IosFrameFiles.For(runDirectory, shot);
        var made = await files.CreateDirectoryAsync(IosFrameFiles.FolderOf(runDirectory, shot), cancellationToken).ConfigureAwait(false);
        foreach (var path in new[] { paths.Frame, paths.Tree, IosFrameFiles.SmallOf(runDirectory, shot) })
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

    /// <param name="Line">The call of the capture program.</param>
    /// <param name="For">The frames that fail when the app doesn't follow.</param>
    /// <param name="Pictures">The frame that is taken after it.</param>
    private sealed record Step(IReadOnlyList<string> Line, IReadOnlyList<IosShot>? For = null, IosShot? Pictures = null);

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
