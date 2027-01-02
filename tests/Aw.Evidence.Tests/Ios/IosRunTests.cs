using System.Text;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Geometry;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Judging;
using Aw.Evidence.Core.Lint;
using Aw.Evidence.Core.Locks;
using Aw.Evidence.Core.Visual;
using Aw.Evidence.Testing;

namespace Aw.Evidence.Tests.Ios;

public sealed class IosRunTests
{
    private const string Home = "/runs/ios-1/6-home-closed/6-home-closed.png";

    private static (RgbaImage Frame, string Tree) Marked(IosPose pose) => (Phone.Drawn(pose, (new Region(200, 300, 30, 30), Phone.Light)), Phone.Tree(pose));

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_folds_the_phone_once_per_pose_shoots_every_screen_and_lets_the_phone_go()
    {
        var harness = new IosRunHarness();

        var summary = (await harness.Run(IosRunHarness.Request(device: "My Duo"))).Value.Summary;

        Assert.Equal(
            [
                "scripts/cap.sh prepare --device My Duo",
                "scripts/cap.sh pose closed",
                "scripts/cap.sh look light",
                "scripts/cap.sh show 6-home",
                "scripts/cap.sh picture /runs/ios-1/6-home-closed/6-home-closed.png /runs/ios-1/6-home-closed/tree.json",
                "scripts/cap.sh show 7-needs-you",
                "scripts/cap.sh picture /runs/ios-1/7-needs-you-closed/7-needs-you-closed.png /runs/ios-1/7-needs-you-closed/tree.json",
                "scripts/cap.sh pose open",
                "scripts/cap.sh look light",
                "scripts/cap.sh show 6-home",
                "scripts/cap.sh picture /runs/ios-1/6-home-open/6-home-open.png /runs/ios-1/6-home-open/tree.json",
                "scripts/cap.sh show 7-needs-you",
                "scripts/cap.sh picture /runs/ios-1/7-needs-you-open/7-needs-you-open.png /runs/ios-1/7-needs-you-open/tree.json",
                "scripts/cap.sh done",
            ],
            harness.Commands.Lines());
        Assert.Equal((DesktopOutcome.Passed, 0, "passed: 4 frames", "iPhone Duo, Xcode 27.3"), (summary.Outcome, summary.ExitCode(), summary.Headline, summary.Device));
        Assert.All(summary.Frames, static f => Assert.Equal(Verdict.Unchanged, f.Verdict));
        Assert.Empty(harness.Judge.CritiqueRequests);
        Assert.Empty(harness.Scratch.Live);
        Assert.Equal(["acquire IosSimulator", "acquire QaStack", "acquire HeavyJob", "release HeavyJob", "release QaStack", "release IosSimulator"], harness.Locks.Events);
        Assert.All(harness.Commands.Calls, static c => Assert.Equal("1", c.Environment["AW_IOS_SIM_LOCK_HELD"]));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(VisualDecision.LooksRight, 0)]
    [InlineData(VisualDecision.LooksOff, 2)]
    [InlineData(VisualDecision.Sloppy, 2)]
    public async Task Changed_pixels_go_to_the_judge_and_only_looks_right_passes(VisualDecision decision, int exit)
    {
        var harness = new IosRunHarness(new FakeJudge().Critiques(IosRunHarness.Says(decision, "the card moved"))) { Shows = static (screen, pose) => screen == "6-home" && pose == IosPose.Closed ? Marked(pose) : (Phone.Blank(pose), Phone.Tree(pose)) };

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal(exit, summary.ExitCode());
        var frame = summary.Frames[0];
        Assert.Equal((exit == 0, 0.28), (frame.Passed, frame.DiffPercent));
        Assert.True(harness.Files.Files.ContainsKey(Assert.IsType<string>(frame.Files.Diff)));
        _ = Assert.Single(harness.Judge.CritiqueRequests);
        _ = Assert.Single(summary.Invocations);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_frame_that_no_judge_answers_for_fails()
    {
        var silent = new IosRunHarness { Shows = static (_, pose) => Marked(pose) };
        var missing = new IosRunHarness(FakeJudge.Unavailable) { Shows = static (_, pose) => Marked(pose) };

        foreach (var harness in new[] { silent, missing })
        {
            var summary = (await harness.Run()).Value.Summary;
            Assert.Equal(2, summary.ExitCode());
            Assert.All(summary.Frames, static f => Assert.Equal((Verdict.Unchecked, false), (f.Verdict, f.Passed)));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_screen_without_an_approved_frame_is_judged_by_itself()
    {
        var harness = new IosRunHarness(new FakeJudge().Critiques(IosRunHarness.Says(VisualDecision.LooksRight)));
        _ = harness.Files.Without(IosRunHarness.Approved("6-home", IosPose.Closed));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal((0, Verdict.LooksRight, null, null), (summary.ExitCode(), summary.Frames[0].Verdict, summary.Frames[0].DiffPercent, summary.Frames[0].Files.Baseline));
        Assert.Equal((Home, null), (harness.Judge.CritiqueRequests[0].AfterScreenshot, harness.Judge.CritiqueRequests[0].BaselineScreenshot));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_approved_frame_that_cannot_be_read_stops_the_run_unjudged()
    {
        var harness = new IosRunHarness(new FakeJudge().Critiques(IosRunHarness.Says(VisualDecision.LooksRight))) { Shows = static (_, pose) => Marked(pose) };
        _ = harness.Files.Broken.Add(IosRunHarness.Approved("6-home", IosPose.Closed));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal((4, EvidenceErrors.FileUnavailable.Code), (summary.ExitCode(), summary.Error?.Code));
        Assert.DoesNotContain(harness.Judge.CritiqueRequests, static r => r.AfterScreenshot == Home);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_layout_finding_fails_a_frame_whose_pixels_are_unchanged()
    {
        var harness = new IosRunHarness { Shows = static (_, pose) => (Phone.Blank(pose), Phone.Tree(pose, buttonHeight: 30)) };

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal(2, summary.ExitCode());
        Assert.Equal((Verdict.Unchanged, LintRule.TouchTarget), (summary.Frames[0].Verdict, Assert.Single(summary.Frames[0].Lint).Rule));
        Assert.StartsWith("failed: 4 of 4 frames; 6-home closed: touch target: Button \"Reload\" 100x30 points", summary.Headline, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_run_into_a_folder_leaves_no_small_picture_of_a_screen_that_did_not_show()
    {
        var run = new IosRunHarness();
        _ = await run.Run();
        var small = IosFrameFiles.SmallOf(IosRunHarness.RunDirectory, new IosShot(new IosScreen("6-home"), IosPose.Closed));
        Assert.True(run.Files.Files.ContainsKey(small));
        _ = run.Commands.When(static c => c.Argv[1] == "show" && c.Argv[2] == "6-home", static _ => new CommandResult(2, string.Empty, "no screen\n"));

        _ = await run.Run();

        Assert.False(run.Files.Files.ContainsKey(small));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_screen_that_does_not_show_fails_its_frame_and_the_others_are_still_judged()
    {
        var harness = new IosRunHarness();
        _ = harness.Files.With(Home, harness.Codec.Encode(Phone.Blank(IosPose.Closed)));   // an earlier run's frame
        _ = harness.Commands.When(static c => c.Argv[1] == "show" && c.Argv[2] == "6-home", static _ => new CommandResult(2, string.Empty, "x\nthe app closed by itself on 6-home\n"));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal((2, 4), (summary.ExitCode(), summary.Frames.Count));
        Assert.Equal(("the app closed by itself on 6-home", Verdict.Unchecked), (summary.Frames[0].Problem, summary.Frames[0].Verdict));
        Assert.True(summary.Frames[2].Passed);
        Assert.False(harness.Files.Files.ContainsKey(Home));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("prepare")]
    [InlineData("pose")]
    [InlineData("look")]
    [InlineData("show")]
    [InlineData("picture")]
    public async Task A_failure_of_the_capture_program_is_an_errored_run_that_still_lets_the_phone_go(string verb)
    {
        var harness = new IosRunHarness();
        _ = harness.Commands.When(c => c.Argv[1] == verb, static _ => new CommandResult(1, string.Empty, "no simulator"));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal((4, "scripts/cap.sh done"), (summary.ExitCode(), harness.Commands.Lines()[^1]));
        Assert.EndsWith("exited 1: no simulator", summary.Error?.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[]}""", "$.screens: must list at least one screen")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a"},{"name":"A"}]}""", "used twice")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"../a"}]}""", ".name: letters")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"baselines":"../x","screens":[{"name":"a"}]}""", "$.baselines")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a","looks":[]}]}""", ".looks: must name")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a","shows":"../b"}]}""", ".shows: must be")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a","keyboard":" "}]}""", ".keyboard: must name")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a","fold":{"box":"Words","draft":""}}]}""", "needs a box and a draft")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a","keyboard":"Words","fold":{"box":"Words","draft":"x"}}]}""", "neither poses nor keyboard")]
    [InlineData("""{"schema":"ui-evidence.ios-screens/1","capture":["c"],"screens":[{"name":"a","poses":["open"]}]}""", "no chosen screen is captured")]
    public async Task A_manifest_that_breaks_a_rule_or_leaves_nothing_to_look_at_is_refused(string manifest, string why)
    {
        var harness = new IosRunHarness();
        _ = harness.Files.With(IosRunHarness.ManifestPath, Encoding.UTF8.GetBytes(manifest));

        var summary = (await harness.Run(IosRunHarness.Request(poses: [IosPose.Closed]))).Value.Summary;

        Assert.Equal(1, summary.ExitCode());
        Assert.Contains(why, summary.Refusal?.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Commands.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_pose_and_one_screen_can_be_asked_for_and_the_summary_says_so()
    {
        var harness = new IosRunHarness();

        var summary = (await harness.Run(IosRunHarness.Request([IosPose.Open], screens: ["7-needs-you"]))).Value.Summary;

        Assert.Equal([IosPose.Open], summary.Poses);
        Assert.Equal(("7-needs-you", IosPose.Open), (Assert.Single(summary.Frames).Name, summary.Frames[0].Pose));
        Assert.Contains("--screens names no screen", (await harness.Run(IosRunHarness.Request(screens: ["nope"]))).Value.Summary.Refusal?.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_simulator_lock_is_held_until_the_phone_is_let_go_also_when_the_run_is_interrupted()
    {
        var harness = new IosRunHarness();
        var held = new List<(string Verb, bool Held)>();
        _ = harness.Commands.When(
            c =>
            {
                held.Add((c.Argv[1], harness.Locks.IsHeld(LockKind.IosSimulator)));
                return c.Argv[1] == "pose";
            },
            static _ => throw new OperationCanceledException());

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await harness.Run());

        Assert.Equal([("prepare", true), ("pose", true), ("done", true)], held);
        Assert.False(harness.Locks.IsHeld(LockKind.IosSimulator));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LockKind.IosSimulator)]
    [InlineData(LockKind.QaStack)]
    public async Task A_busy_lock_leaves_no_summary_and_opens_no_simulator(LockKind kind)
    {
        var harness = new IosRunHarness();
        await using var held = (await harness.Locks.AcquireAsync(kind, TimeSpan.Zero, TestContext.Current.CancellationToken)).Value;

        Assert.Equal(EvidenceErrors.LockBusy.Code, (await harness.Run()).Error.Code);
        Assert.False(harness.Files.Files.ContainsKey("/runs/ios-1/summary.json"));
        Assert.Empty(harness.Commands.Calls);
        Assert.Equal(kind == LockKind.IosSimulator, harness.Locks.IsHeld(LockKind.IosSimulator));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, "closed open")]
    [InlineData("open,closed", "closed open")]
    [InlineData("open", "open")]
    [InlineData("folded", null)]
    [InlineData("", null)]
    public void The_poses_flag_takes_known_names_only(string? text, string? poses) =>
        Assert.Equal(poses, IosPoses.Parse(text) is { } read ? string.Join(' ', read.Select(IosPoses.NameOf)) : null);

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, "light light-large dark dark-large")]
    [InlineData("dark-large,light", "light dark-large")]
    [InlineData("sepia", null)]
    [InlineData("", null)]
    public void The_looks_flag_takes_known_names_only(string? text, string? looks) =>
        Assert.Equal(looks, IosLooks.Parse(text) is { } read ? string.Join(' ', read.Select(IosLooks.NameOf)) : null);
}
