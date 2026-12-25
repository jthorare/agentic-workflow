using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace Aw.Sindri.Ui.Views.Setup;

/// <summary>Extracts dropped local folder paths from an Avalonia drag transfer (OS file drops and file:// URIs).</summary>
internal static class SetupDropPaths
{
    internal static bool HasFolders(IDataTransfer data) => data.Contains(DataFormat.File) || ParseUriPaths(data.TryGetText()).Length > 0;

    internal static string[] Extract(IDataTransfer data)
    {
        string[] files = [.. (data.TryGetFiles() ?? []).Select(static f => f.TryGetLocalPath()).OfType<string>().Where(static p => p.Length > 0)];
        return files.Length > 0 ? files : ParseUriPaths(data.TryGetText());
    }

    private static string[] ParseUriPaths(string? text) => string.IsNullOrWhiteSpace(text)
        ? []
        : [.. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static line => Uri.TryCreate(line, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : null)
            .OfType<string>()
            .Where(static p => p.Length > 0)];
}
