using Aw.Kernel.Json;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Writes and removes a launch's brief file. A brief is an extra: a failure leaves it out and stops nothing.</summary>
internal static class ColumnBriefFile
{
    private static readonly System.Text.Json.JsonSerializerOptions _json = AwJson.CreateOptions(LauncherJsonContext.Default, indented: false);

    /// <summary>Removes the older brief first, so no text brings one that was written for another; then writes this one, when there is one.</summary>
    internal static bool Put(string directory, LaunchId launch, string prompt, string? context)
    {
        var path = Path.Combine(directory, launch.Value + LaunchFiles.BriefSuffix);
        try
        {
            _ = File.Exists(path) && OwnerOnly.TryDelete(path);
            if (context is null)
            {
                return false;
            }

            OwnerOnly.EnsureDirectory(directory);
            OwnerOnly.WriteAtomically(path, AwJson.Serialize(new ColumnBriefDocument(prompt, context), _json));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // boundary: the text goes in without the brief, and board_card_get still answers
        }
    }
}
