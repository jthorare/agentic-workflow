using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Platform;

[Lane(TestLane.Unit)]
public sealed class FakeClipboardContractTests : ClipboardContract
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_delayed_write_changes_the_text_only_after_acceptance(bool accepted)
    {
        var clipboard = new FakeClipboard();
        var token = TestContext.Current.CancellationToken;
        Assert.True(await clipboard.SetText("first", token));
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        clipboard.WriteGate = gate;

        var pending = clipboard.SetText("second", token);
        Assert.Equal("first", clipboard.Text);
        gate.SetResult(accepted);

        Assert.Equal(accepted, await pending);
        Assert.Equal(accepted ? "second" : "first", clipboard.Text);
    }

    protected override IClipboard Create() => new FakeClipboard();

    protected override IClipboard CreateRefusing() => new FakeClipboard { Refuse = true };

    protected override Task<string?> Held(IClipboard clipboard) => Task.FromResult(((FakeClipboard)clipboard).Text);
}
