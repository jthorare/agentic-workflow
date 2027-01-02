using Aw.Evidence.Core.Data;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Ids;
using Aw.Evidence.Core.Usage;

namespace Aw.Evidence.Core.Ios;

/// <summary>An ios-run's record, written to &lt;run-dir&gt;/summary.json (schema 'ui-evidence.ios/1'). Every key is always written.</summary>
/// <param name="Schema">Always <see cref="SchemaName"/>.</param>
/// <param name="Kind">Always 'ios'.</param>
/// <param name="RunId">The run (the run directory's name).</param>
/// <param name="StartedAt">When the run started (UTC).</param>
/// <param name="FinishedAt">When the run finished (UTC).</param>
/// <param name="AppBuild">The --app-build commit, when given.</param>
/// <param name="Device">The simulator, as the capture program named it; null when the run stopped before one was ready.</param>
/// <param name="ManifestSha256">SHA-256 of the screens manifest.</param>
/// <param name="Poses">The poses asked for: a run of one pose says so.</param>
/// <param name="Looks">The looks asked for.</param>
/// <param name="Outcome">How the run ended; agrees with the exit code.</param>
/// <param name="Headline">One line, 200 characters at most, scrubbed.</param>
/// <param name="Frames">Every screen in every pose and look, in manifest order.</param>
/// <param name="Invocations">Every model call.</param>
/// <param name="Refusal">Set when an input was refused (exit 1).</param>
/// <param name="Error">Set when the run errored (exit 4).</param>
public sealed record IosSummary(
    string Schema,
    string Kind,
    RunId RunId,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    string? AppBuild,
    string? Device,
    string ManifestSha256,
    IReadOnlyList<IosPose> Poses,
    IReadOnlyList<IosLook> Looks,
    DesktopOutcome Outcome,
    string Headline,
    IReadOnlyList<IosFrameResult> Frames,
    IReadOnlyList<ModelInvocation> Invocations,
    CodedMessage? Refusal,
    CodedMessage? Error)
{
    /// <summary>The schema this build writes.</summary>
    public const string SchemaName = "ui-evidence.ios/1";

    /// <summary>The 'kind' an ios summary carries.</summary>
    public const string KindName = "ios";

    /// <summary>The process exit code this summary's outcome stands for.</summary>
    /// <returns>0 passed, 2 failed, 1 refused, 4 errored.</returns>
    public int ExitCode() => Outcome switch
    {
        DesktopOutcome.Passed => 0,
        DesktopOutcome.Failed => 2,
        DesktopOutcome.Refused => 1,
        DesktopOutcome.Errored => 4,
        _ => 4,
    };
}
