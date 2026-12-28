using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The page of one agent's session over made-up conversations, with the real terminal view over a made-up frame. Nothing is dialled.</summary>
internal static class SessionFixtures
{
    private const string Title = "Retry the order export";

    private static readonly DateTimeOffset _morning = new(2026, 1, 1, 9, 12, 0, TimeSpan.Zero);

    private static readonly MateMessageView[] _talk =
    [
        new(1, "you", _morning, "retry the export when the bucket is slow"),
        new(2, "mate", _morning.AddMinutes(2), "Done in acme/shop. The pull request is https://github.com/acme/shop/pull/88."),
    ];

    /// <summary>The sample screens by name.</summary>
    /// <param name="shows">The home screen with a page over its tabs.</param>
    /// <returns>The screens.</returns>
    internal static Dictionary<string, Func<object>> Screens(Func<PhonePage, HomeViewModel> shows) => new(StringComparer.Ordinal)
    {
        ["12-session-chat"] = () => Screen(shows, "idle"),
        ["12b-session-terminal"] = () => Screen(shows, "idle", then: static (_, tab) => tab.OpenTerminal.Execute(parameter: null)),
        ["12c-session-asks"] = () => Screen(shows, "asking"),
        ["12d-session-read-only"] = () => Screen(shows, "idle", canSend: false),
        ["12e-session-ended"] = () => Screen(shows, "ended"),
        ["12f-session-away"] = () => Screen(shows, "idle", then: static (home, _) => home.Follow(Aw.RemoteLink.Core.LinkState.Reconnecting(1))),
        ["12g-session-starting"] = () => Screen(shows, "unknown", conversation: null),
        ["12h-session-no-chat"] = () => Screen(shows, "idle", provider: "cursor"),
        ["12i-session-may-have-arrived"] = () => Screen(shows, "idle", then: static (_, tab) => Say(tab, "and close the old branch")),
        ["12j-session-refused"] = () => Screen(shows, "idle", refuses: true, then: static (_, tab) => Say(tab, "and close the old branch")),
        ["12k-session-waiting"] = () => Screen(shows, "working", delivers: true, then: static (_, tab) => Say(tab, "then run the tests")),
    };

    private static void Say(SessionTab tab, string text)
    {
        tab.Chat.Draft = text;
        tab.Chat.Send.Execute(parameter: null);
    }

    private static HomeViewModel Screen(
        Func<PhonePage, HomeViewModel> shows, string state, string? conversation = "a", bool canSend = true, string provider = "claude-code",
        bool refuses = false, bool delivers = false, Action<HomeViewModel, SessionTab>? then = null)
    {
        var view = new SessionRead(new MateMessagesView(conversation, state, conversation is null ? [] : _talk), canSend);
        var tab = new SessionTab(
            new WallTarget(provider, "api"), new Canned(view, refuses, delivers), static () => WallFixtures.Open(columns: 40, state: null), new Nothing(), new StillClock());
        var home = shows(new PhonePage(Title, tab, static () => new SessionPageView()));
        then?.Invoke(home, tab);
        return home;
    }

    private sealed class Nothing : IChatMemory
    {
        public KeptChat? Load() => null;

        public void Save(KeptChat chat)
        {
        }
    }

    private sealed class Canned(SessionRead view, bool refuses, bool delivers) : ISessionSource
    {
        public Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken) => Task.FromResult<Result<SessionRead>>(view);

        public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken) =>
            Task.FromResult<Result<MateMessagesView>>(SindriUiErrors.Unreachable.With("nothing older here"));

        public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken)
        {
            if (refuses)
            {
                return Task.FromResult<Result<MateMessageResult>>(new Error("SND-MATE-013", ErrorKind.Refused, "the box on the computer holds another text"));
            }

            return Task.FromResult(delivers
                ? new MateMessageResult(body.Id, "delivered")
                : (Result<MateMessageResult>)SindriUiErrors.Unreachable.With("the link dropped"));
        }
    }
}
