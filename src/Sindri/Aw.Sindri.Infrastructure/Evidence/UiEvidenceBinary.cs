namespace Aw.Sindri.Infrastructure.Evidence;

/// <summary>Where the ui-evidence binary is: AW_UI_EVIDENCE_BIN, else beside the running sindri.</summary>
internal static class UiEvidenceBinary
{
    /// <summary>Finds it.</summary>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="sindriPath">The running sindri binary's path, or null when unknown.</param>
    /// <returns>The path, which may not exist; null when there is nowhere to look.</returns>
    internal static string? Locate(Func<string, string?> environment, string? sindriPath) =>
        environment("AW_UI_EVIDENCE_BIN") is { Length: > 0 } given ? given
        : Path.GetDirectoryName(sindriPath) is { Length: > 0 } folder ? Path.Combine(folder, "ui-evidence")
        : null;
}
