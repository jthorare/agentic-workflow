namespace Aw.Sindri.Ui.Terminal;

/// <summary>A file on the clipboard or in a drop, not read yet.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Length">Its size in bytes, known before it is read.</param>
/// <param name="Read">Reads it.</param>
internal sealed record TerminalFile(string Name, long Length, Func<CancellationToken, Task<byte[]>> Read);
