using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Platform;

[Lane(TestLane.Unit)]
public sealed class AvaloniaFolderLauncherContractTests : FolderLauncherContract
{
    protected override Task<bool> OpenFolder(string path) =>
        new AvaloniaLauncher(() => throw new Xunit.Sdk.XunitException("Unexpected window lookup")).OpenFolder(path);
}
