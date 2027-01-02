using System.Text;
using Aw.Evidence.Core.Data;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Judging;
using Aw.Evidence.Core.Visual;
using Aw.Evidence.Features.IosRun;
using Aw.Evidence.Testing;
using Aw.Kernel;
using Aw.Kernel.Services;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Evidence.Tests.Ios;

/// <summary>The ios-run slice over in-memory fakes: the capture program "writes" a dark frame at one pixel per point and a tree with one good button, and every frame has an equal approved one.</summary>
internal sealed class IosRunHarness
{
    internal const string Repo = "/work/repo";
    internal const string ManifestPath = "/work/repo/docs/ios-screens.json";
    internal const string RunDirectory = "/runs/ios-1";
    internal const string Manifest = """{"schema":"ui-evidence.ios-screens/1","capture":["scripts/cap.sh"],"baselines":"approved","screens":[{"name":"6-home"},{"name":"7-needs-you"}]}""";

    internal IosRunHarness(FakeJudge? judge = null)
    {
        Judge = judge ?? new FakeJudge();
        _ = Files.With(ManifestPath, Encoding.UTF8.GetBytes(Manifest));
        foreach (var pose in IosPoses.All)
        {
            foreach (var screen in new[] { "6-home", "7-needs-you" })
            {
                _ = Files.With(Approved(screen, pose), Codec.Encode(Phone.Blank(pose)));
            }
        }

        _ = Commands.When(static c => c.Argv[1] == "prepare", static _ => new CommandResult(0, "Xcode is ready\niPhone Duo, Xcode 27.3\n", string.Empty)).When(static c => c.Argv[1] == "picture", Picture);
    }

    internal InMemoryRunFiles Files { get; } = new();

    internal InMemoryMachineLocks Locks { get; } = new();

    internal FakeDesktopCommands Commands { get; } = new();

    internal FakeScratchDirectories Scratch { get; } = new();

    internal FakeImageCodec Codec { get; } = new();

    internal FakeJudge Judge { get; }

    /// <summary>What the phone shows, by screen and pose.</summary>
    internal Func<string, IosPose, (RgbaImage Frame, string Tree)> Shows { get; set; } = static (_, pose) => (Phone.Blank(pose), Phone.Tree(pose));

    internal static string Approved(string screen, IosPose pose, IosLook look = IosLook.Light) => $"/work/repo/docs/approved/{new IosShot(new IosScreen(screen), pose, look).Name}.png";

    internal static IosRunRequest Request(IReadOnlyList<IosPose>? poses = null, string? device = null, IReadOnlyList<string>? screens = null, IReadOnlyList<IosLook>? looks = null) =>
        new(ManifestPath, RunDirectory, Repo, TimeSpan.Zero, poses ?? IosPoses.All, looks ?? IosLooks.All, device, AppBuild: "abc123", screens);

    internal ValueTask<Result<IosRunResponse>> Run(IosRunRequest? request = null)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 9, 0, 0, TimeSpan.Zero));
        var service = new ValidatingService<IosRunRequest, IosRunResponse>(
            new IosRunService(
                new DataRunFiles(Files, new FakeTextScrubber(), TestJson.Options), Files, Locks, new IosCapture(Commands, Scratch, Files),
                new IosJudging(Files, Codec, new VisualGate(Files, Codec, Judge, clock, TestJson.Options), Judge, new FakeEvidenceSettings(), new SequentialIds()), clock, TestJson.Options),
            new IosRunValidator());
        return service.Handle(request ?? Request(), TestContext.Current.CancellationToken);
    }

    internal static VisualVerdict Says(VisualDecision decision, params string[] reasons) => new(decision, reasons, Usage: null);

    private CommandResult Picture(CommandSpec command)
    {
        var folder = command.Argv[2].Split('/')[^2];
        var closed = folder.LastIndexOf("-closed", StringComparison.Ordinal);
        var pose = closed > 0 ? IosPose.Closed : IosPose.Open;
        var screen = folder[..(closed > 0 ? closed : folder.LastIndexOf("-open", StringComparison.Ordinal))];
        var (frame, tree) = Shows(screen, pose);
        _ = Files.With(command.Argv[2], Codec.Encode(frame)).With(command.Argv[3], Encoding.UTF8.GetBytes(tree));
        return new CommandResult(0, string.Empty, string.Empty);
    }
}
