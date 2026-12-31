using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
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
        ["12-session-chat"] = () => Screen(shows, new("idle")),
        ["12b-session-terminal"] = () => Screen(shows, new("idle"), then: static (_, tab) => tab.OpenTerminal.Execute(parameter: null)),
        ["12c-session-asks"] = () => Screen(shows, new("asking")),
        ["12d-session-read-only"] = () => Screen(shows, new("idle", CanSend: false)),
        ["12e-session-ended"] = () => Screen(shows, new("ended")),
        ["12f-session-away"] = () => Screen(shows, new("idle"), then: static (home, _) => home.Follow(LinkState.Reconnecting(1))),
        ["12g-session-starting"] = () => Screen(shows, new("unknown", Conversation: null)),
        ["12h-session-no-chat"] = () => Screen(shows, new("idle", Provider: "cursor")),
        ["12i-session-may-have-arrived"] = () => Screen(shows, new("idle"), then: static (_, tab) => Say(tab, "and close the old branch")),
        ["12j-session-refused"] = () => Screen(shows, new("idle", Refuses: "SND-MATE-013"), then: static (_, tab) => Say(tab, "and close the old branch")),
        ["12l-session-not-open"] = () => Screen(shows, new("unknown", Conversation: null, Closed: true)),
        ["12m-session-dismiss"] = () => Screen(shows, new("idle", Refuses: "SND-CHAT-004"), then: static (_, tab) => Say(tab, "and close the old branch")),
        ["12k-session-waiting"] = () => Screen(shows, new("working", Delivers: true), then: static (_, tab) => Say(tab, "then run the tests")),
    };

    private static void Say(SessionTab tab, string text)
    {
        tab.Chat.Draft = text;
        tab.Chat.Send.Execute(parameter: null);
    }

    private static HomeViewModel Screen(Func<PhonePage, HomeViewModel> shows, Sample sample, Action<HomeViewModel, SessionTab>? then = null)
    {
        var view = new SessionRead(new MateMessagesView(sample.Conversation, sample.State, sample.Conversation is null ? [] : _talk), sample.CanSend, sample.Closed ? SessionWords.NotOpen : null);
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
        var tab = new SessionTab(
            new WallTarget(sample.Provider, "api"), new Canned(view, sample.Refuses, sample.Delivers), static () => WallFixtures.Open(columns: 40, state: null), new Nothing(), new StillClock());
#pragma warning restore CA2000
        var home = shows(new PhonePage(Title, tab, static () => new SessionPageView()));
        then?.Invoke(home, tab);
        return home;
    }

    private sealed record Sample(string State, string? Conversation = "a", bool CanSend = true, string Provider = "claude-code", string? Refuses = null, bool Delivers = false, bool Closed = false);

    private sealed class Nothing : IChatMemory
    {
        public KeptChat? Load() => null;

        public void Save(KeptChat chat)
        {
        }
    }

    private sealed class Canned(SessionRead view, string? refuses, bool delivers) : ISessionSource
    {
        public Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken) => Task.FromResult<Result<SessionRead>>(view);

        public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken) =>
            Task.FromResult<Result<MateMessagesView>>(SindriUiErrors.Unreachable.With("nothing older here"));

        public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken)
        {
            if (refuses is not null)
            {
                return Task.FromResult<Result<MateMessageResult>>(new Error(refuses, ErrorKind.Conflict, "the box on the computer holds another text"));
            }

            return Task.FromResult(delivers
                ? new MateMessageResult(body.Id, "delivered")
                : (Result<MateMessageResult>)SindriUiErrors.Unreachable.With("the link dropped"));
        }
    }
}
