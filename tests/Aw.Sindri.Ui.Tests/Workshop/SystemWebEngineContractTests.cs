using Avalonia.Headless;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>The desktop's engine as far as it goes without a window: no browser process starts here.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class SystemWebEngineContractTests : WebEngineContract
{
    protected override IWebEngine Ready() => new SystemWebEngine(static () => true);

    protected override IWebEngine NotInstalled() => new SystemWebEngine(static () => false);

    protected override async Task OnUi(Func<Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SystemWebEngineContractTests).Assembly).Dispatch(async () =>
        {
            await body();
            return true;
        }, TestContext.Current.CancellationToken);

    [Fact]
    public void An_engine_installed_meanwhile_is_found_without_a_restart()
    {
        var installed = false;
        var engine = new SystemWebEngine(() => installed);
        Assert.Contains("libwebkit2gtk-4.1-0", engine.Missing, StringComparison.Ordinal);

        installed = true;

        Assert.Null(engine.Missing);
    }
}
