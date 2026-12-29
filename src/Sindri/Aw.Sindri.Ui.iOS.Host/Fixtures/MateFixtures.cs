using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The Mate tab with a made-up session: sample chats, and the real terminal view over one made-up frame. Nothing is dialled.</summary>
internal static class MateFixtures
{
    private const string Frame = """{"t":"frame","seq":1,"rows":["> what is blocked right now?","","Two things wait on you:","  1. the push approval for acme/shop","  2. Claude usage (3 sessions)","",">"],"cursor":{"x":2,"y":6},"w":40,"h":7,"inMode":0,"alt":0,"dead":0}""";

    private static readonly DateTimeOffset _morning = new(2026, 1, 1, 9, 12, 0, TimeSpan.Zero);

    private static readonly MateMessageView[] _talk =
    [
        new(1, "you", _morning, "what is blocked right now?"),
        new(2, "mate", _morning.AddMinutes(1), "Two things wait on you:\n\n1. the push approval for acme/shop\n2. Claude usage (3 sessions)\n\nThe pull request is https://github.com/acme/shop/pull/88."),
        new(3, "you", _morning.AddMinutes(4), "approve the push once the checks pass, and tell me when it is out"),
        new(4, "mate", _morning.AddMinutes(5), "Will do. I'm watching the checks."),
    ];

    // longer than the phone shows at once
    private static readonly MateMessageView _report = new(5, "mate", _morning.AddMinutes(9), string.Join("\n\n", Enumerable.Repeat("The checks passed on the push for acme/shop. The cart total now adds the tax once, and the test that failed before passes.", 20)));

    private static readonly MateMessageView _preview = new(5, "mate", _morning.AddMinutes(9), "The preview runs at http://localhost:3000/orders and the log is file:///Users/dev/shop/build.log");

    // 500 messages of one to thirteen lines, to read back through by hand
    private static readonly MateMessageView[] _history = [.. Enumerable.Range(1, 500).Select(static i => new MateMessageView(
        i, i % 3 == 0 ? "you" : "mate", _morning.AddMinutes(i), string.Create(CultureInfo.InvariantCulture, $"Message {i}. ") + string.Join(' ', Enumerable.Repeat("The checks passed on acme/shop.", i * 7 % 13))))];

    /// <summary>The Mate tab's sample screens by name.</summary>
    /// <param name="home">The home screen on the Mate tab, with one of the sample chats.</param>
    /// <returns>The screens.</returns>
    internal static Dictionary<string, Func<object>> Screens(Func<string, HomeViewModel> home) => new(StringComparer.Ordinal)
    {
        ["9-mate"] = () => home("talk"),
        ["9b-mate-restart"] = () => Tapped(home("talk"), static tab => tab.Mate.Act),
        ["9c-mate-terminal"] = () => Tapped(home("talk"), static tab => tab.OpenTerminal),
        ["9d-mate-working"] = () => home("working"),
        ["9e-mate-asks"] = () => home("asking"),
        ["9f-mate-not-arrived"] = () => Tapped(home("lost"), static tab => Say(tab, "and close the old branch")),
        ["9g-mate-new-conversation"] = () => home("new"),
        ["9h-mate-stopped"] = () => home("stopped"),
        ["9i-mate-no-chat"] = () => home("none"),
        ["9j-mate-command"] = () => Tapped(home("command"), static tab => Say(tab, "/clear")),
        ["9k-mate-long-message"] = () => home("long"),
        ["9l-mate-older-messages"] = () => home("older"),
        ["9m-mate-start"] = () => Tapped(home("stopped"), static tab => tab.Mate.Act),
        ["9n-mate-stopped-after-messages"] = () => Tapped(home("stops"), static tab => tab.Reload),
        ["9p-mate-unread"] = () => home("unread"),
        ["9o-mate-starting"] = () => Tapped(home("starting"), static tab =>
        {
            tab.Mate.Act.Execute(parameter: null);
            return tab.Mate.Confirm;
        }),
        ["9q-mate-start-with-chat"] = () => Tapped(home("stops"), static tab =>
        {
            tab.Reload.Execute(parameter: null);
            return tab.Mate.Act;
        }),
        ["9r-mate-checking"] = () => Tapped(home("checking"), static tab => tab.Mate.Act),
        ["9s-mate-500-messages"] = () => home("history"),
        ["9t-mate-older-fails"] = () => home("older-fails"),
        ["9u-mate-empty-first-answer"] = () => home("empty-first"),
        ["9v-mate-link-on-computer"] = () => LinkTapped(home("links")),
        ["9w-mate-update"] = () => home("old"),
        ["9x-mate-chat-update"] = () => home("old-chat"),
    };

    /// <summary>The tab with one of the sample chats.</summary>
    /// <param name="sample">'talk', 'working', 'asking', 'lost', 'new', 'command', 'stopped', 'stops', 'starting', 'unread', 'checking', 'none', 'long', 'older', 'history', 'older-fails', 'empty-first', 'links', 'old' or 'old-chat'.</param>
    /// <returns>The tab.</returns>
    internal static MateTab Tab(string sample)
    {
        var talk = new MateMessagesView("a", Is(sample, "working") || Is(sample, "asking") ? sample : "idle", _talk);
        var reads = new Queue<MateMessagesView>(sample switch
        {
            "none" => [new MateMessagesView(Conversation: null, "unknown", [])],
            "new" => [talk with { More = true }, new MateMessagesView("b", "idle", [new(1, "mate", _morning.AddMinutes(9), "I'm new here. What do you need?")])],
            "long" => [talk with { Messages = [.. _talk, _report] }],
            "links" => [talk with { Messages = [.. _talk, _preview] }],
            "older" => [talk with { Messages = _talk[2..], Earlier = true }],   // why: few enough that the line above them shows
            "history" => [talk with { Messages = _history[^50..], Earlier = true }],
            "older-fails" => [talk with { Messages = _talk[2..], Earlier = true }],   // why: they don't fill the screen, so it asks at once
            "empty-first" => [talk with { Messages = [], Earlier = true, Before = 501 }, talk with { Messages = [] }],   // why: an idle Mate over a huge tool result
            _ => [talk],
        });
        // why: the loading line of older pages waits on the clock
        var clock = Is(sample, "history") || Is(sample, "empty-first") ? TimeProvider.System : new StillClock(Is(sample, "none") ? TimeSpan.FromSeconds(30) : default);
        var mate = Mate(sample);
        try
        {
            var tab = new MateTab(mate, new ChatTalk(
                (_, _, _) => Task.FromResult(Read(sample, reads)),
                static (_, _) => Task.FromResult<Result<MateMessageResult>>(SindriUiErrors.Unreachable.With("the link dropped")),
                clock, MateChatWords.Subject)
            {
                ReadOlder = Older(sample),
            });
            mate = null; // why: the tab disposes it from here on
            return tab;
        }
        finally
        {
            mate?.Dispose();
        }
    }

    // the next of the sample's reads; a Sindri from before the Mate's routes refuses them to a phone
    private static Result<MateMessagesView> Read(string sample, Queue<MateMessagesView> reads)
    {
        if (Is(sample, "old") || Is(sample, "old-chat"))
        {
            return OldRoute();
        }

        return reads.Count > 1 ? reads.Dequeue() : reads.Peek();
    }

    private static Error OldRoute() => new("SND-AUTH-002", ErrorKind.Forbidden, "made up");

    // What reads older messages: after a wait that is long enough to say so, or never. Without it they are left to the computer.
    private static Func<long, string, CancellationToken, Task<Result<MateMessagesView>>>? Older(string sample) => sample switch
    {
        "history" or "empty-first" => History,
        "older-fails" => static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(SindriUiErrors.Unreachable.With("the link dropped")),
        _ => null,
    };

    private static async Task<Result<MateMessagesView>> History(long before, string conversation, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(800), cancellationToken).ConfigureAwait(true);
        var (to, from) = ((int)before - 1, Math.Max(1, (int)before - 50));
        return new MateMessagesView(conversation, "idle", _history[(from - 1)..to], from > 1, Before: from > 1 ? from : null);
    }

    // Where the Mate stands in a sample: 'stops' runs at the first read, so that its messages show, and is stopped from then on.
    private static PhoneMateViewModel Mate(string sample)
    {
        var first = Stands(Is(sample, "stopped") || Is(sample, "starting") ? "stopped" : "running");
        var later = Is(sample, "stops") ? Stands("stopped") : first;
        var start = Is(sample, "starting") ? new TaskCompletionSource<Result<MateStatusView>>(TaskCreationOptions.RunContinuationsAsynchronously).Task : first;   // why: a start that never ends
        var unread = Is(sample, "unread") || Is(sample, "checking") ? Task.FromResult<Result<MateStatusView>>(new Error("SND-UI-002", ErrorKind.Unavailable, "Sindri's API doesn't answer")) : null;
        if (Is(sample, "old"))
        {
            unread = Task.FromResult<Result<MateStatusView>>(OldRoute());
        }

        var read = 0;
        return new PhoneMateViewModel(_ => unread ?? (read++ > 0 ? later : first), _ => start, _ => start, static target => new PhoneTerminal(new OneFrame(), static () => new Uri("http://127.0.0.1:7415"), target), Is(sample, "checking") ? new StillClock() : TimeProvider.System);   // why: a look that stays on screen
    }

    private static Task<Result<MateStatusView>> Stands(string state) => Task.FromResult<Result<MateStatusView>>(new MateStatusView(state, "snd-mate"));

    // the link to the computer's own preview was tapped
    private static HomeViewModel LinkTapped(HomeViewModel home)
    {
        var tab = (MateTab)home.Pages.Single(static p => string.Equals(p.Label, "Mate", StringComparison.Ordinal)).Model;
        if (tab.Chat.Lines.OfType<ChatBubble>().LastOrDefault() is { Links: [var first, ..] } bubble)
        {
            _ = bubble.Link.Open(first.Address, static (_, _) => Task.FromResult(false));
        }

        return home;
    }

    private static HomeViewModel Tapped(HomeViewModel home, Func<MateTab, PhoneCommand> tap)
    {
        tap((MateTab)home.Pages.Single(static p => string.Equals(p.Label, "Mate", StringComparison.Ordinal)).Model).Execute(parameter: null);
        return home;
    }

    private static PhoneCommand Say(MateTab tab, string text)
    {
        tab.Chat.Draft = text;
        return tab.Chat.Send;
    }

    private static bool Is(string sample, string name) => string.Equals(sample, name, StringComparison.Ordinal);

    private sealed class OneFrame : ITerminalConnector, ITerminalLink
    {
        public int? CloseCode => null;

        public Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken) => Task.FromResult<ITerminalLink?>(this);

        public async IAsyncEnumerable<TerminalServerMessage> Read([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return TerminalSocketMessages.Parse(Frame);
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(true);
        }

        public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(true);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
