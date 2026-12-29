using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Terminal;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Ui.Phone.Tests.Support.UiWait;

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

    [Fact]
    public Task A_key_is_not_timed_to_a_picture_of_the_next_connection() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        var arrived = new List<string>();
        var clock = new FakeTimeProvider();   // why: it stands still, so no key is given up for its age
        var times = new KeyTimes(new TerminalLatency(clock, static _ => { }), clock, arrived.Add);
        using var terminal = new PhoneTerminal(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), times: times);
        var window = await Live(terminal, link);

        window.KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();
        link.Break();
        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        next.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);

        Assert.Empty(arrived);
        window.Close();
    });
}
