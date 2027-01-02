namespace Aw.Evidence.Features.RunScript;

/// <summary>Where a run adds its screen to the pack that Sindri reads.</summary>
/// <param name="Directory">The pack's folder (absolute).</param>
/// <param name="BaselineKey">The screen's own name.</param>
/// <param name="Card">The card the pack is about.</param>
/// <param name="Head">The commit the pack is about.</param>
public sealed record SindriPackTarget(string Directory, string BaselineKey, string Card, string Head);
