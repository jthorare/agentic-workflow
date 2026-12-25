namespace Aw.Sindri.Ui.Desktop;

/// <summary>ui/freezes.log: one line per freeze, readable by the user only, at most <see cref="Lines"/> lines.</summary>
/// <param name="path">The file.</param>
internal sealed class FreezeLog(string path)
{
    /// <summary>The most lines the file holds; the oldest go first.</summary>
    internal const int Lines = 200;

    private readonly Lock _writing = new();   // each write reads the file and replaces it: two at once would lose a line

    /// <summary>Adds a line. A log that can't be written is skipped: it must not end the app.</summary>
    /// <param name="line">The line, without its end.</param>
    public void Write(string line)
    {
        using var alone = _writing.EnterScope();
        try
        {
            OwnerOnly.CreateDirectory(Path.GetDirectoryName(path)!); // why: the log is built over a file path, never a root
            var lines = File.Exists(path) ? File.ReadAllLines(path) : [];
            var temp = path + ".tmp";
            File.Delete(temp);   // a leftover or a link is never written through
            using (var stream = OwnerOnly.Open(temp, FileMode.CreateNew, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                foreach (var kept in lines.TakeLast(Lines - 1).Append(line))
                {
                    writer.WriteLine(kept);
                }
            }

            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
