namespace Aw.Sindri.Infrastructure.Sandbox;

#pragma warning disable MA0182 // why: Aw.Sindri.Launch uses it through InternalsVisibleTo, and MA0182 only looks inside this assembly
/// <summary>A launch's Seatbelt files folder. The run area outlives the launch (its stored plan is read later), so the folder goes on its own.</summary>
internal static class AgentFilesFolder
{
    /// <summary>Removes the folder, best effort.</summary>
    /// <param name="folder">The folder; a missing one is fine.</param>
    internal static void Remove(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // best effort, as for the session home
        }
    }
}
