using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A link that draws and then breaks, again and again, is not dialled without rest.</summary>
[Trait("Lane", "unit")]
public sealed class TerminalBreakTests
{
    private readonly FakeTerminals _terminals = new();
    private readonly FakeTimeProvider _clock = new();

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalBreakTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    private PhoneTerminal Open() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), _clock);

    private void AddBroken()
    {
        var link = _terminals.Add();
        link.Say(FakeTerminals.Frame);
        link.Close(4999);
    }

    // why: the links are few, so a terminal that dials without rest runs out of them and this test still ends
    [Fact]
    public Task A_link_that_breaks_after_every_picture_is_dialled_with_a_growing_pause() => OnUi(async () =>
    {
        for (var i = 0; i < 6; i++)
        {
            AddBroken();
        }

        using var terminal = Open();
        var dials = 2;   // the first break is dialled at once
        foreach (var pause in (int[])[1, 2, 4])
        {
            await Until(() => _terminals.Opened.Count >= dials);
            Assert.Equal(dials, _terminals.Opened.Count);
            _clock.Advance(TimeSpan.FromSeconds(pause) - TimeSpan.FromMilliseconds(1));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(dials, _terminals.Opened.Count);
            _clock.Advance(TimeSpan.FromMilliseconds(1));
            dials++;
        }

        await Until(() => _terminals.Opened.Count == dials);
    });

    [Fact]
    public Task A_link_that_held_for_a_while_is_dialled_at_once_again() => OnUi(async () =>
    {
        AddBroken();
        var held = _terminals.Add();
        _ = _terminals.Add();
        using var terminal = Open();
        var window = new Window { Width = 381, Height = 678, Content = terminal.View };
        window.Show();
        held.Say(FakeTerminals.Frame);
        held.Say("""{"t":"ping"}""");
        await Until(() => _terminals.Sent.Count == 1);
        _clock.Advance(TimeSpan.FromSeconds(15));
        held.Say("""{"t":"ping"}""");
        await Until(() => _terminals.Sent.Count == 2);
        _clock.Advance(TimeSpan.FromSeconds(15));

        held.Close(4999);
        await Until(() => _terminals.Opened.Count == 3);
        window.Close();
    });
}
