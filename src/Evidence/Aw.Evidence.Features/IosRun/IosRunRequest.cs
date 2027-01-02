using Aw.Evidence.Core.Ios;

namespace Aw.Evidence.Features.IosRun;

/// <summary>Captures the phone app's screens on the iPhone Duo simulator, folded and unfolded, and judges each frame.</summary>
/// <param name="ManifestPath">The phone screens manifest (absolute).</param>
/// <param name="RunDirectory">The run directory (absolute); its name is the run id.</param>
/// <param name="Repo">The repository under test (absolute): where the capture program runs.</param>
/// <param name="LockTimeout">How long to wait for each machine lock.</param>
/// <param name="Poses">The poses to capture.</param>
/// <param name="Looks">The looks to capture, of those each screen asks for.</param>
/// <param name="Device">The simulator's name; the capture program picks one when null.</param>
/// <param name="AppBuild">The app build (commit) under test, when verified.</param>
/// <param name="Screens">Only these screens (names from the manifest); every screen when null.</param>
public sealed record IosRunRequest(
    string ManifestPath,
    string RunDirectory,
    string Repo,
    TimeSpan LockTimeout,
    IReadOnlyList<IosPose> Poses,
    IReadOnlyList<IosLook> Looks,
    string? Device = null,
    string? AppBuild = null,
    IReadOnlyList<string>? Screens = null);
