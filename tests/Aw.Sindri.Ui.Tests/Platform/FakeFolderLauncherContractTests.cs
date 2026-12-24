using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Platform;

[Lane(TestLane.Unit)]
public sealed class FakeFolderLauncherContractTests : FolderLauncherContract
{
    protected override Task<bool> OpenFolder(string path)
    {
        var launcher = new FakeFolderLauncher();
        launcher.Replies.Enqueue(Task.FromResult(true));
        return launcher.OpenFolder(path);
    }
}
