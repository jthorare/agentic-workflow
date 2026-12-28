using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

[Lane(TestLane.Unit)]
public sealed class FakeWebEngineContractTests : WebEngineContract
{
    protected override IWebEngine Ready() => new FakeWebEngine();

    protected override IWebEngine NotInstalled() => new FakeWebEngine { Missing = "Install the browser library." };

    protected override Task OnUi(Func<Task> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return body();
    }
}
