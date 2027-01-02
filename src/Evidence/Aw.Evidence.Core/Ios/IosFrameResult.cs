using Aw.Evidence.Core.Lint;
using Aw.Evidence.Core.Visual;

namespace Aw.Evidence.Core.Ios;

/// <summary>One screen in one pose and look: what the layout rules found, the visual verdict and where its images are.</summary>
/// <param name="Name">The screen.</param>
/// <param name="Pose">The pose.</param>
/// <param name="Size">The screen's size in points, 'WxH'.</param>
/// <param name="Passed">True when the screen was captured, no rule found anything and the verdict is unchanged or looks-right.</param>
/// <param name="Problem">Why there is no frame to judge (the app didn't show the screen, an unreadable picture); null otherwise.</param>
/// <param name="Lint">What the layout rules found; any entry fails the frame.</param>
/// <param name="Advice">Lint findings that don't fail the frame (edges that are almost in line).</param>
/// <param name="Verdict">The visual verdict.</param>
/// <param name="Reasons">The judge's reasons.</param>
/// <param name="DiffPercent">The share of pixels that differ from the approved frame, in percent; null when there was none to compare with.</param>
/// <param name="Files">The images (absolute paths).</param>
/// <param name="Look">The look.</param>
public sealed record IosFrameResult(
    string Name,
    IosPose Pose,
    string Size,
    bool Passed,
    string? Problem,
    IReadOnlyList<LintFinding> Lint,
    IReadOnlyList<LintFinding> Advice,
    Verdict Verdict,
    IReadOnlyList<string> Reasons,
    double? DiffPercent,
    IosFrameFiles Files,
    IosLook Look = IosLook.Light);
