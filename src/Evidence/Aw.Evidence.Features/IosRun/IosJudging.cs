using Aw.Evidence.Core;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Ids;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Judging;
using Aw.Evidence.Core.Settings;
using Aw.Evidence.Core.Usage;
using Aw.Evidence.Core.Visual;
using Aw.Kernel;
using Aw.Kernel.Ids;

namespace Aw.Evidence.Features.IosRun;

/// <summary>
/// Judges the captured frames: the layout rules over the app's element tree and the picture, then the visual gate (the approved frame pixel by pixel, and one
/// critique when pixels differ or nothing is approved yet). A frame passes only without a layout finding and with the verdict unchanged or looks-right.
/// </summary>
internal sealed class IosJudging(IRunFiles files, IImageCodec codec, VisualGate gate, IJudge judge, IEvidenceSettings settings, IIdGenerator ids)
{
    private const int AtOnce = 4;   // critiques are model calls: a run without approved frames would wait for dozens in a row

    internal async ValueTask<Result<IReadOnlyList<IosFrameResult>>> JudgeAsync(
        IosPlan plan,
        IosCaptured captured,
        InvocationLog log,
        CancellationToken cancellationToken)
    {
        var instance = RunInstanceId.From(ids.NewId().ToString("D"));
        var images = await judge.JevImagesOnAsync(cancellationToken).ConfigureAwait(false);
        List<IosFrameResult> results = [];
        foreach (var batch in plan.Frames.Chunk(AtOnce))
        {
            var judging = batch.Select(f => JudgeOneAsync(new Frame(plan, f, instance, images), captured, cancellationToken));
            var judged = await Task.WhenAll(judging).ConfigureAwait(false);
            foreach (var (result, calls) in judged)
            {
                if (result.IsError)
                {
                    return result.Error;
                }

                results.Add(result.Value);
                foreach (var call in calls.All)
                {
                    log.Record(call);
                }
            }
        }

        return results;
    }

    private async Task<(Result<IosFrameResult> Result, InvocationLog Calls)> JudgeOneAsync(
        Frame frame,
        IosCaptured captured,
        CancellationToken cancellationToken)
    {
        InvocationLog calls = new();
        if (captured.Problems.TryGetValue(frame.Shot.Name, out var problem))
        {
            return (Unjudged(frame, problem), calls);
        }

        var picture = await files.ReadAsync(frame.Files.Frame, cancellationToken).ConfigureAwait(false);
        var tree = await files.ReadAsync(frame.Files.Tree, cancellationToken).ConfigureAwait(false);
        var image = picture.Bind(b => codec.Decode(b));
        var read = tree.Bind(b => PhoneTreeReader.Read(b));
        if (image.IsError || read.IsError)
        {
            return (Unjudged(frame, $"the capture can't be read: {(image.IsError ? image.Error : read.Error).Message}"), calls);
        }

        var input = await CompareWithAsync(frame, image.Value, cancellationToken).ConfigureAwait(false);
        if (input.IsError)
        {
            return (input.Error, calls);
        }

        var found = PhoneLayout.Check(read.Value, image.Value, frame.Shot.Screen, frame.Shot.Pose).ToLookup(PhoneLayout.IsAdvice);
        var visual = await gate.DecideAsync(input.Value, calls, cancellationToken).ConfigureAwait(false);
        var passed = !found[false].Any() && visual.Verdict is Verdict.Unchanged or Verdict.LooksRight;
        return (
            new IosFrameResult(
                frame.Shot.Screen.Name,
                frame.Shot.Pose,
                IosPoses.SizeOf(frame.Shot.Pose).Describe(),
                passed,
                Problem: null,
                [.. found[false]],
                [.. found[true]],
                visual.Verdict,
                visual.Reasons,
                visual.DiffScore is { } score ? Math.Round(score * 100, 2, MidpointRounding.AwayFromZero) : null,
                frame.Files with { Baseline = input.Value.Baseline, Diff = visual.DiffImage },
                frame.Shot.Look),
            calls);
    }

    private async ValueTask<Result<VisualGateInput>> CompareWithAsync(Frame frame, RgbaImage image, CancellationToken cancellationToken)
    {
        var baseline = await CopyBaselineAsync(frame, cancellationToken).ConfigureAwait(false);
        if (baseline.IsError)
        {
            return baseline.Error;
        }

        var small = await ShrinkAsync(frame, image, cancellationToken).ConfigureAwait(false);
        return small.IsError ? small.Error : Input(frame, small.Value, baseline.Value);
    }

    // Approved frames are kept at one pixel per point, a ninth of the simulator's pixels: a run writes its own like that too, to compare and to approve.
    private async ValueTask<Result<string>> ShrinkAsync(Frame frame, RgbaImage image, CancellationToken cancellationToken)
    {
        var folder = RunPath.Combine(frame.Plan.Request.RunDirectory, "at-1x");
        var path = RunPath.Combine(folder, frame.Shot.Name + ".png");
        var scale = Math.Max(1, image.Width / IosPoses.SizeOf(frame.Shot.Pose).W);
        var made = await files.CreateDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);
        var written = made.IsError ? made : await files.WriteAsync(path, codec.Encode(ImageOps.Shrink(image, scale)), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : path;
    }

    // The judge reads pictures in the run's own folder only. Null when this frame has no approved one; any other failed read stops the run, so a comparison is never skipped unseen.
    private async ValueTask<Result<string?>> CopyBaselineAsync(Frame frame, CancellationToken cancellationToken)
    {
        if (frame.Plan.BaselineOf(frame.Shot) is not { } approved)
        {
            return Results.Success<string?>(value: null);
        }

        var bytes = await files.ReadAsync(approved, cancellationToken).ConfigureAwait(false);
        if (bytes.IsError)
        {
            return string.Equals(bytes.Error.Code, EvidenceErrors.FileNotFound.Code, StringComparison.Ordinal)
                ? Results.Success<string?>(value: null)
                : bytes.Error;
        }

        var copy = RunPath.Combine(frame.Folder, "baseline.png");
        var written = await files.WriteAsync(copy, bytes.Value, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : Results.Success<string?>(copy);
    }

    // why: without an approved frame the judge sees every pixel; with one, both sides have the same size
    private VisualGateInput Input(Frame frame, string small, string? baseline) => new(
        baseline is null ? frame.Files.Frame : small,
        baseline,
        HasFailedSteps: false,
        frame.Instance,
        frame.Folder,
        new VerdictCacheContext(
            VerdictCacheContext.CurrentPromptVersion,
            settings.VisualModel,
            frame.Plan.Request.AppBuild,
            frame.Shot.Name,
            Fixtures: null,
            $"{IosPoses.NameOf(frame.Shot.Pose)} {IosLooks.NameOf(frame.Shot.Look)}",
            "ios-simulator",
            frame.JevImages),
        VerdictCache.Empty);

    private static IosFrameResult Unjudged(Frame frame, string problem) =>
        new(
            frame.Shot.Screen.Name,
            frame.Shot.Pose,
            IosPoses.SizeOf(frame.Shot.Pose).Describe(),
            Passed: false,
            problem,
            [],
            [],
            Verdict.Unchecked,
            [],
            DiffPercent: null,
            frame.Files,
            frame.Shot.Look);

    private sealed record Frame(IosPlan Plan, IosShot Shot, RunInstanceId Instance, bool JevImages)
    {
        internal IosFrameFiles Files => IosFrameFiles.For(Plan.Request.RunDirectory, Shot);

        internal string Folder => IosFrameFiles.FolderOf(Plan.Request.RunDirectory, Shot);
    }
}
