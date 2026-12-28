using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

public sealed partial class PhoneTerminalTypingTests
{
    [Fact]
    public Task A_typed_key_is_timed_to_the_next_picture() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var arrived = new List<string>();
        var times = new KeyTimes(new TerminalLatency(TimeProvider.System, static _ => { }), TimeProvider.System, arrived.Add);
        using var terminal = new PhoneTerminal(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), times: times);
        var window = await Live(terminal, link);
        Assert.Empty(arrived);

        window.KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();
        link.Say(Screen(40));
        await Until(() => arrived.Count == 1);

        window.Close();
    });
}
