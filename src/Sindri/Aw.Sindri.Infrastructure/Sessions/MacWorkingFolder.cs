namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>One process and the folder it works in, as lsof reads them.</summary>
/// <param name="Pid">The process.</param>
/// <param name="Command">Its command name.</param>
/// <param name="Folder">Its working folder, a real path.</param>
internal sealed record MacWorkingFolder(int Pid, string Command, string Folder);
