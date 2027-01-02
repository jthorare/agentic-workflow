namespace Aw.Evidence.Features.IosRun;

/// <summary>What the capture produced besides the files.</summary>
/// <param name="Device">The simulator, as the capture program named it.</param>
/// <param name="Problems">Why a screen has no frame, by <see cref="Core.Ios.IosShot.Name"/>.</param>
internal sealed record IosCaptured(string Device, IReadOnlyDictionary<string, string> Problems);
