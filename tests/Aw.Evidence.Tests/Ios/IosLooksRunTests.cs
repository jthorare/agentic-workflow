using System.Text;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Images;
using Aw.Evidence.Core.Ios;
using Aw.Evidence.Core.Lint;
using Aw.Evidence.Core.Visual;

namespace Aw.Evidence.Tests.Ios;

/// <summary>What a screen's entry asks for besides its two poses: looks, the keyboard, and a fold with the app running.</summary>
public sealed class IosLooksRunTests
{
    private static IosRunHarness With(string screen)
    {
        var harness = new IosRunHarness();
        var manifest = $$"""{"schema":"ui-evidence.ios-screens/1","capture":["scripts/cap.sh"],"baselines":"approved","screens":[{{screen}}]}""";
        _ = harness.Files.With(IosRunHarness.ManifestPath, Encoding.UTF8.GetBytes(manifest));
        return harness;
    }

    private static string[] Verbs(IosRunHarness harness) => [.. harness.Commands.Lines().Select(static l => l["scripts/cap.sh ".Length..].Split(" /runs")[0])];

    [Fact, Trait("Lane", "unit")]
    public async Task Each_look_of_a_screen_is_a_frame_of_its_own_and_the_phone_still_folds_once_per_pose()
    {
        var harness = With("""{"name":"6-home","looks":["light","dark-large"]}""");
        _ = harness.Files.With(IosRunHarness.Approved("6-home", IosPose.Open, IosLook.DarkLarge), harness.Codec.Encode(Phone.Blank(IosPose.Open)));

        var summary = (await harness.Run()).Value.Summary;

        string[] pose = ["look light", "show 6-home", "picture", "look dark-large", "show 6-home", "picture"];
        Assert.Equal(["prepare", "pose closed", .. pose, "pose open", .. pose, "done"], Verbs(harness), StringComparer.Ordinal);
        Assert.Equal(
            ["6-home-closed.png", "6-home-open.png", "6-home-closed-dark-large.png", "6-home-open-dark-large.png"],
            summary.Frames.Select(static f => Path.GetFileName(f.Files.Frame)),
            StringComparer.Ordinal);
        Assert.Equal([Verdict.Unchanged, Verdict.Unchanged, Verdict.Unchecked, Verdict.Unchanged], summary.Frames.Select(static f => f.Verdict));
        Assert.StartsWith("failed: 1 of 4 frames; 6-home closed dark-large: visual", summary.Headline, StringComparison.Ordinal);
        Assert.Contains("| 6-home, dark-large |", IosComment.Render(summary, static p => p), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_frame_of_three_pixels_per_point_is_compared_with_an_approved_one_of_one_pixel_per_point()
    {
        var harness = With("""{"name":"6-home","poses":["closed"]}""");
        harness.Shows = static (_, pose) => (RgbaImage.Filled(466 * 3, 678 * 3, Phone.Dark), Phone.Tree(pose));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal((Verdict.Unchanged, 0d), (Assert.Single(summary.Frames).Verdict, summary.Frames[0].DiffPercent));
        var toApprove = harness.Codec.Decode(harness.Files.Files["/runs/ios-1/at-1x/6-home-closed.png"]).Value;
        Assert.Equal((466, 678), (toApprove.Width, toApprove.Height));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Only_the_looks_asked_for_are_taken_and_the_summary_says_so()
    {
        var harness = With("""{"name":"6-home","looks":["light","dark"]},{"name":"7-needs-you"}""");

        var summary = (await harness.Run(IosRunHarness.Request(looks: [IosLook.Dark]))).Value.Summary;

        Assert.Equal([IosLook.Dark], summary.Looks);
        Assert.Equal([("6-home", IosLook.Dark), ("6-home", IosLook.Dark)], summary.Frames.Select(static f => (f.Name, f.Look)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_keyboard_entry_shows_another_entry_s_screen_and_fails_when_no_keyboard_comes_up()
    {
        var harness = With("""{"name":"2-form-keyboard","shows":"2-form","keyboard":"Host","poses":["closed"]}""");

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal(["prepare", "pose closed", "look light", "show 2-form --keyboard Host", "picture", "done"], Verbs(harness), StringComparer.Ordinal);
        Assert.Equal(LintRule.Keyboard, Assert.Single(Assert.Single(summary.Frames).Lint).Rule);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fold_types_a_draft_once_and_takes_both_frames_from_the_app_that_kept_running()
    {
        var harness = With("""{"name":"F-card","shows":"6c-card","fold":{"box":"Reply","draft":"Go on","keeps":["Retry the export"]}}""");
        harness.Shows = static (_, pose) => (Phone.Blank(pose), Phone.FormTree(pose, pose == IosPose.Open ? "Go on" : ""));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal(["prepare", "pose closed", "look light", "show 6c-card --type Reply Go on", "pose open", "picture", "pose closed", "picture", "done"], Verbs(harness), StringComparer.Ordinal);
        Assert.Equal([LintRule.LostOnFold], summary.Frames[0].Lint.Select(static f => f.Rule));
        Assert.Equal("the draft is \"\" and was \"Go on\"", summary.Frames[0].Lint[0].Detail);
        Assert.Empty(summary.Frames[1].Lint);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fold_whose_screen_never_shows_fails_both_frames_and_ends_no_run()
    {
        var harness = With("""{"name":"F-card","fold":{"box":"Reply","draft":"Go on"}},{"name":"6-home"}""");
        _ = harness.Commands.When(static c => c.Argv[1] == "show" && c.Argv[2] == "F-card", static _ => new CommandResult(2, string.Empty, "no text box"));

        var summary = (await harness.Run()).Value.Summary;

        Assert.Equal(["no text box", "no text box", null, null], summary.Frames.Select(static f => f.Problem), StringComparer.Ordinal);
        Assert.Equal(2, harness.Commands.Lines().Count(static l => l.Contains(" picture ", StringComparison.Ordinal)));
    }
}
