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
        IChatMemory memory = context.ChatFolder is { } root
            ? new LateChatMemory(
                new ChatFile(root, context.Computer.Id.Value, $"{target.Provider}/{target.Id}", context.Clock),
                $"{context.Computer.Id.Value}/{target.Provider}/{target.Id}",
                context.Writes)
            : new Unkept();
        var terminals = PhoneTerminal.For(context);
        var page = new SessionTab(target, new RemoteSessionSource(context.Api, context.Address, target), () => terminals(target), memory, context.Clock);
        page.Chat.Announce = context.Announce;
        return page;
    }

    // a phone without a folder keeps nothing
    private sealed class Unkept : IChatMemory
    {
        public KeptChat? Load() => null;

        public void Save(KeptChat chat)
        {
        }
    }
}
