namespace Aw.Sindri.Ui.Testing;

/// <summary>Folder launchers refuse unsafe paths before asking the desktop to open anything.</summary>
public abstract class FolderLauncherContract
{
    /// <summary>Asks the adapter to open a synthetic path.</summary>
    /// <param name="path">An invalid path.</param>
    /// <returns>Whether the adapter accepted the request.</returns>
    protected abstract Task<bool> OpenFolder(string path);

    [Theory]
    [InlineData("relative/folder")]
    [InlineData("//server.invalid/share")]
    [InlineData(@"/\server.invalid/share")]
    [InlineData(@"\/server.invalid/share")]
    [InlineData("/Synthetic.app/Contents/..")]
    [InlineData("C:/Synthetic.app/.")]
    public async Task Invalid_paths_never_reach_the_desktop(string path) =>
        Expect.True(!await OpenFolder(path));
}
