using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Only a saved computer and an allowlisted read-only destination cross the external boundary.</summary>
internal sealed record PendingNavigation(ComputerId ComputerId, PhoneTabId Tab, DateTimeOffset ExpiresAt, Guid Nonce)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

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
