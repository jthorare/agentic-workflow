using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>The way from the row of an agent that asks to the chat with it.</content>
internal sealed partial class NeedsYouViewModel
{
    /// <summary>Gets what puts the chat with a session over the tabs, under a title; null for a tab that offers none.</summary>
    internal Action<string, WallTarget>? ShowChat { get; init; }

    private static string? SessionOf(NeedsYouRowView row) => row.Open?.Session;

    // why: only the asking agent's row speaks for a session; a name without a chat, such as one made from a process, gets no button
    private PhoneCommand? ChatOf(NeedsYouRowView row) =>
        ShowChat is { } show && string.Equals(row.Kind, "agent-asks", StringComparison.Ordinal) && CardRefs.Terminal(SessionOf(row)) is { HasChat: true } target
            ? new PhoneCommand(() => show(row.Title, target))
            : null;
}
