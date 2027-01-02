namespace Aw.Sindri.Cli.Delegation;

/// <summary>Finds 'sindri-server': beside the running 'sindri', whose links are followed first, and nowhere else. PATH is never searched, so a planted program can't run as the server.</summary>
internal static class ServerBinary
{
    /// <summary>The program's name.</summary>
    internal const string Name = "sindri-server";

    /// <summary>The server beside <paramref name="sindri"/>.</summary>
    /// <param name="sindri">This program's own path.</param>
    /// <returns>Its path, or null when this path is unknown or no server is there.</returns>
    internal static string? Find(string? sindri) => SiblingProgram.Find(sindri, Name, "Aw.Sindri.Host");
}
