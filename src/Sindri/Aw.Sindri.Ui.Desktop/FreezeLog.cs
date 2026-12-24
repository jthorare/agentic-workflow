namespace Aw.Sindri.Ui.Desktop;

/// <summary>ui/freezes.log: one line per freeze, readable by the user only, at most <see cref="Lines"/> lines.</summary>
/// <param name="path">The file.</param>
internal sealed class FreezeLog(string path)
{
    /// <summary>The most lines the file holds; the oldest go first.</summary>
    internal const int Lines = 200;

    public void Write(string line) => throw new NotSupportedException();
}
