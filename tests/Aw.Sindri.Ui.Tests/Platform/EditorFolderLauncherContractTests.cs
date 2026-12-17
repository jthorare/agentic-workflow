using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Platform;

[Lane(TestLane.Unit)]
public sealed class EditorFolderLauncherContractTests : FolderLauncherContract
{
    protected override Task<bool> OpenFolder(string path)
    {
        var inner = new AvaloniaLauncher(() => throw new Xunit.Sdk.XunitException("Unexpected window lookup"));
        var editor = new EditorLauncher(inner, () => throw new Xunit.Sdk.XunitException("Unexpected editor lookup"),
            _ => throw new Xunit.Sdk.XunitException("Unexpected editor launch"));
        return editor.OpenFolder(path);
    }
}
