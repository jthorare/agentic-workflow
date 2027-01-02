using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>The repo's phone screens (schema 'ui-evidence.ios-screens/1'): which to capture, with which program, and where the approved frames are. Unknown keys are refused.</summary>
/// <param name="Schema">Always <see cref="SchemaName"/>.</param>
/// <param name="Capture">The program that drives the simulator, and its arguments; a relative program is the repo's.</param>
/// <param name="Screens">The screens, in the order they are reported.</param>
/// <param name="Baselines">The folder of approved frames (&lt;screen&gt;-&lt;pose&gt;[-&lt;look&gt;].png), relative to the manifest's folder; no frame is compared when null.</param>
/// <param name="TimeoutSeconds">How long one call of the capture program may take; <see cref="DefaultTimeoutSeconds"/> when null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IosManifest(
    string Schema,
    IReadOnlyList<string> Capture,
    IReadOnlyList<IosScreen> Screens,
    string? Baselines = null,
    int? TimeoutSeconds = null)
{
    /// <summary>The schema this build reads.</summary>
    public const string SchemaName = "ui-evidence.ios-screens/1";

    /// <summary>The time limit of a capture call when the manifest names none: the first one builds the app.</summary>
    public const int DefaultTimeoutSeconds = 1800;
}
