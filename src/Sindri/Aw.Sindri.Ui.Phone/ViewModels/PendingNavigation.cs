using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Only a saved computer and an allowlisted read-only destination cross the external boundary. <see cref="Parse"/> never fills in a note.</summary>
internal sealed record PendingNavigation(ComputerId ComputerId, PhoneTabId Tab, DateTimeOffset ExpiresAt, Guid Nonce)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>Gets what the checked notification was about, or null for a plain link.</summary>
    internal PhoneNote? Note { get; private init; }

    /// <summary>Makes the way to what a checked notification is about.</summary>
    internal static PendingNavigation For(ComputerId computer, PhoneNote note, DateTimeOffset now) =>
        new(computer, TabOf(note), now + Lifetime, Guid.NewGuid()) { Note = note };

    internal static PhoneTabId TabOf(PhoneNote note) => note.Category switch
    {
        NoticeCategories.PrReady => PhoneTabId.Reviews,
        NoticeCategories.MateUpdate => PhoneTabId.Mate,
        _ => PhoneTabId.NeedsYou,
    };

    internal static PendingNavigation? Parse(string computerId, string destination, DateTimeOffset expiresAt, Guid nonce)
    {
        var id = ComputerId.Create(computerId);
        PhoneTabId? tab = destination switch
        {
            "boards" => PhoneTabId.Boards,
            "projects" => PhoneTabId.Projects,
            "reviews" => PhoneTabId.Reviews,
            "needs-you" => PhoneTabId.NeedsYou,
            "mate" => PhoneTabId.Mate,
            "wall" => PhoneTabId.Wall,
            "usage" => PhoneTabId.Usage,
            _ => null,
        };
        return id.IsSuccess && tab.HasValue && nonce != Guid.Empty ? new(id.Value, tab.Value, expiresAt, nonce) : null;
    }
}
