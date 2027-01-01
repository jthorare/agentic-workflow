namespace Aw.Sindri.Core.Workshop;

/// <summary>One step of a workshop file: what a person approves and Sindri starts.</summary>
/// <param name="Name">Its name, unique in the file.</param>
/// <param name="Kind">A command or a server.</param>
/// <param name="Run">The program and its arguments; no shell reads them. An argument may hold '{port}' (the server's own port) or '{port:name}' (an earlier server's).</param>
/// <param name="Dir">The folder it runs in, relative to the worktree; null for the worktree itself.</param>
/// <param name="Ready">The path that answers when a server is ready; null for a command.</param>
/// <param name="Settings">A file with settings, relative to the worktree, that become environment variables; its values are never shown.</param>
/// <param name="Open">Whether this server's page is the one that opens.</param>
public sealed record WorkshopStep(string Name, WorkshopStepKind Kind, IReadOnlyList<string> Run, string? Dir = null, string? Ready = null, string? Settings = null, bool Open = false)
{
    /// <summary>The program and its arguments with the ports filled in.</summary>
    /// <param name="ports">The port of each server started so far, this step's own too, by name.</param>
    /// <returns>The words.</returns>
    public IReadOnlyList<string> Words(IReadOnlyDictionary<string, int> ports)
    {
        ArgumentNullException.ThrowIfNull(ports);
        return [.. Run.Select(word => WorkshopPorts.Fill(word, server => ports[server.Length == 0 ? Name : server]))];
    }
}
