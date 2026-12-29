using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

/// <content>The page as the app makes it.</content>
internal sealed partial class SessionTab
{
    /// <summary>The page of one session of the connected computer.</summary>
    /// <param name="context">What it is made from.</param>
    /// <param name="target">The session.</param>
    /// <returns>The page.</returns>
    internal static SessionTab For(PhoneTabContext context, WallTarget target)
    {
        var now = target;
        var terminals = PhoneTerminal.For(context);
        var memory = new MovingChatMemory(Memory(context, target));
        var source = new FollowedSession(
            target,
            session => new RemoteSessionSource(context.Api, context.Address, session),
            token => context.Api.Sessions(context.Address(), new SessionQuery(), token));
        var page = new SessionTab(target, source, () => terminals(now), memory, context.Clock) { Seeks = () => source.Seeks };
        source.Followed = own =>
        {
            now = own;
            memory.Move(Memory(context, own));
            page.Retarget(own);
        };
        page.Chat.Announce = context.Announce;
        return page;
    }

    private static IChatMemory Memory(PhoneTabContext context, WallTarget target) => context.ChatFolder is { } root
        ? new LateChatMemory(
            new ChatFile(root, context.Computer.Id.Value, $"{target.Provider}/{target.Id}", context.Clock),
            $"{context.Computer.Id.Value}/{target.Provider}/{target.Id}",
            context.Writes)
        : new Unkept();

    // a phone without a folder keeps nothing
    private sealed class Unkept : IChatMemory
    {
        public KeptChat? Load() => null;

        public void Save(KeptChat chat)
        {
        }
    }
}
