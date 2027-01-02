using System.Text.Json;
using Aw.Evidence.Core;
using Aw.Evidence.Core.Ios;
using Aw.Kernel;

namespace Aw.Evidence.Features.IosRun;

/// <summary>What one run captures: the request, the manifest and the screens chosen from it.</summary>
/// <param name="Request">The request.</param>
/// <param name="Manifest">The manifest.</param>
/// <param name="Screens">The screens to capture, in manifest order.</param>
internal sealed record IosPlan(IosRunRequest Request, IosManifest Manifest, IReadOnlyList<IosScreen> Screens)
{
    /// <summary>Every frame of the run, screen by screen.</summary>
    internal IEnumerable<IosShot> Frames { get; } =
    [
        .. from screen in Screens
           from look in Request.Looks
           where screen.TakenIn.Contains(look)
           from pose in Request.Poses
           where screen.Poses is null || screen.Poses.Contains(pose)
           select new IosShot(screen, pose, look),
    ];

    /// <summary>Where the approved frame would be; null when the manifest names no folder.</summary>
    internal string? BaselineOf(IosShot shot) =>
        Manifest.Baselines is { } folder ? $"{Request.ManifestPath[..Request.ManifestPath.LastIndexOf('/')]}/{folder}/{shot.Name}.png" : null;

    /// <summary>Reads the manifest and picks the screens; any problem is a refusal.</summary>
    internal static Result<IosPlan> Read(IosRunRequest request, byte[] manifest, JsonSerializerOptions json)
    {
        var read = IosManifestReader.Read(manifest, json);
        if (read.IsError)
        {
            return read.Error with { Message = $"manifest {request.ManifestPath}: {read.Error.Message}" };
        }

        var unknown = (request.Screens ?? []).Where(n => !read.Value.Screens.Any(s => string.Equals(s.Name, n, StringComparison.Ordinal))).ToList();
        if (unknown.Count > 0)
        {
            return EvidenceErrors.Invalid.With($"--screens names no screen of the manifest: {string.Join(", ", unknown)}");
        }

        var screens = request.Screens is { Count: > 0 } names
            ? [.. read.Value.Screens.Where(s => names.Contains(s.Name, StringComparer.Ordinal))]
            : read.Value.Screens;
        var plan = new IosPlan(request, read.Value, screens);

        // a run that looks at nothing must not pass
        return plan.Frames.Any() ? plan : EvidenceErrors.Invalid.With("no chosen screen is captured in the chosen poses and looks");
    }
}
