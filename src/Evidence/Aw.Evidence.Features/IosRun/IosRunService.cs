using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Data;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Ids;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Locks;
using Aw.Evidence.Core.Usage;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Evidence.Features.IosRun;

/// <summary>
/// Runs the phone evidence: clears the run directory's summary, reads the manifest (a problem is a refusal, exit 1), then under the simulator, QA-stack and heavy-job locks
/// captures every screen in every pose and look and judges each frame. A summary is written on every path once the manifest's file has been read, except a lock that
/// stayed busy (exit 75). A failure of the environment (the build, the simulator, the fold) is an errored run (exit 4), never a pass.
/// </summary>
internal sealed class IosRunService(
    DataRunFiles files,
    IRunFiles runFiles,
    IMachineLocks locks,
    IosCapture capture,
    IosJudging judging,
    TimeProvider clock,
    JsonSerializerOptions json)
    : IService<IosRunRequest, IosRunResponse>
{
    public async ValueTask<Result<IosRunResponse>> Handle(IosRunRequest request, CancellationToken cancellationToken)
    {
        var prepared = await files.PrepareRunDirectoryAsync(request.RunDirectory, cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        var bytes = await files.ReadAsync(request.ManifestPath, cancellationToken).ConfigureAwait(false);
        if (bytes.IsError)
        {
            return bytes.Error;
        }

        var run = new RunFacts(request, ContentHash.Sha256Hex(bytes.Value), clock.GetUtcNow(), files.ScrubberFor([], []), new InvocationLog());
        var plan = IosPlan.Read(request, bytes.Value, json);
        if (plan.IsError)
        {
            return await StopAsync(run, plan.Error, cancellationToken).ConfigureAwait(false);
        }

        // why: first, because another run can keep the simulator for long, and this one must not hold the box's build slot while it waits.
        var simulator = await locks.AcquireAsync(LockKind.IosSimulator, request.LockTimeout, cancellationToken).ConfigureAwait(false);
        if (simulator.IsError)
        {
            return await RefusedLockAsync(run, simulator.Error, cancellationToken).ConfigureAwait(false);
        }

        await using (simulator.Value.ConfigureAwait(false))
        {
            return await RunWithSimulatorAsync(run, plan.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<IosRunResponse>> RunWithSimulatorAsync(RunFacts run, IosPlan plan, CancellationToken cancellationToken)
    {
        var lease = await StackLocks.AcquireAsync(locks, run.Request.LockTimeout, cancellationToken).ConfigureAwait(false);
        if (lease.IsError)
        {
            return await RefusedLockAsync(run, lease.Error, cancellationToken).ConfigureAwait(false);
        }

        await using (lease.Value.ConfigureAwait(false))
        {
            return await RunLockedAsync(run, plan, cancellationToken).ConfigureAwait(false);
        }
    }

    // A busy lock is exit 75 without a summary.
    private async ValueTask<Result<IosRunResponse>> RefusedLockAsync(RunFacts run, Error error, CancellationToken cancellationToken) =>
        error.Kind == ErrorKind.Timeout ? error : await StopAsync(run, error, cancellationToken).ConfigureAwait(false);

    private async ValueTask<Result<IosRunResponse>> RunLockedAsync(RunFacts run, IosPlan plan, CancellationToken cancellationToken)
    {
        var captured = await capture.RunAsync(plan, cancellationToken).ConfigureAwait(false);
        if (captured.IsError)
        {
            return await StopAsync(run, captured.Error, cancellationToken).ConfigureAwait(false);
        }

        var named = run with { Device = captured.Value.Device };
        var frames = await judging.JudgeAsync(plan, captured.Value, run.Log, cancellationToken).ConfigureAwait(false);
        return frames.IsError
            ? await StopAsync(named, frames.Error, cancellationToken).ConfigureAwait(false)
            : await WriteAsync(named, Finished(named, frames.Value), cancellationToken).ConfigureAwait(false);
    }

    private ValueTask<Result<IosRunResponse>> StopAsync(RunFacts run, Error error, CancellationToken cancellationToken)
    {
        var coded = new CodedMessage(error.Code, run.Scrubber.Scrub(error.Message));
        var summary = error.Kind == ErrorKind.Unavailable
            ? Compose(run, DesktopOutcome.Errored, "errored: " + error.Message, []) with { Error = coded }
            : Compose(run, DesktopOutcome.Refused, $"refused: {error.Code} {error.Message}", []) with { Refusal = coded };
        return WriteAsync(run, summary, cancellationToken);
    }

    private async ValueTask<Result<IosRunResponse>> WriteAsync(RunFacts run, IosSummary summary, CancellationToken cancellationToken)
    {
        var markdown = Encoding.UTF8.GetBytes(IosComment.Render(summary, static path => path));
        var report = await runFiles.WriteAsync(RunPath.Combine(run.Request.RunDirectory, "report.md"), markdown, cancellationToken).ConfigureAwait(false);
        if (report.IsError)
        {
            return report.Error;
        }

        var written = await files.WriteDocumentAsync(run.Request.RunDirectory, summary, cancellationToken).ConfigureAwait(false);
        return written.Map(static w => new IosRunResponse(w.Summary, w.Document));
    }

    private IosSummary Finished(RunFacts run, IReadOnlyList<IosFrameResult> frames)
    {
        var failed = frames.Where(static f => !f.Passed).ToList();
        if (failed.Count == 0)
        {
            var passed = string.Create(CultureInfo.InvariantCulture, $"passed: {frames.Count} {(frames.Count == 1 ? "frame" : "frames")}");
            return Compose(run, DesktopOutcome.Passed, passed, frames);
        }

        var first = $"{failed[0].Name} {IosPoses.NameOf(failed[0].Pose)}{(failed[0].Look == IosLook.Light ? "" : " " + IosLooks.NameOf(failed[0].Look))}: {IosComment.WhyNot(failed[0])}";
        var headline = string.Create(CultureInfo.InvariantCulture, $"failed: {failed.Count} of {frames.Count} frames; {first}");
        return Compose(run, DesktopOutcome.Failed, headline, frames);
    }

    private IosSummary Compose(RunFacts run, DesktopOutcome outcome, string headline, IReadOnlyList<IosFrameResult> frames) =>
        new(
            IosSummary.SchemaName,
            IosSummary.KindName,
            RunId.From(RunPath.NameOf(run.Request.RunDirectory)),
            run.Started,
            clock.GetUtcNow(),
            run.Request.AppBuild,
            run.Device,
            run.Sha256,
            run.Request.Poses,
            run.Request.Looks,
            outcome,
            RecordedText.Of(run.Scrubber, headline, RecordedText.HeadlineLimit),
            frames,
            run.Log.All,
            Refusal: null,
            Error: null);

    private sealed record RunFacts(IosRunRequest Request, string Sha256, DateTimeOffset Started, ITextScrubber Scrubber, InvocationLog Log)
    {
        internal string? Device { get; init; }
    }
}
