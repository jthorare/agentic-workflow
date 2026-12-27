using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workflow.Engine.Effects;

namespace Aw.Sindri.Features.WaitingNotice;

/// <summary>
/// The desk's banner for what waits: the first user of <see cref="Core.WaitingNotices.WaitingRule"/>. It names the board and never the question.
/// 'notifications.banners: false' in the profile turns it off; a notice that fails leaves the row in Needs You.
/// </summary>
/// <param name="notices">The desk's notices.</param>
/// <param name="profile">The live profile, for the switch.</param>
/// <param name="scrubber">Scrubs a board's name.</param>
internal sealed class WaitingBanner(IDeskNotices notices, IApprovedProfile profile, ITextScrubber scrubber) : Core.WaitingNotices.IWaitingTeller
{
    private const int MaxNames = 3;
    private const int MaxName = 60;

    public async ValueTask Tell(Core.WaitingNotices.WaitingBatch batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var live = await profile.Latest(cancellationToken).ConfigureAwait(false);
        if (!live.IsError && !NotificationSettings.ShowsBanners(live.Value?.Profile.Notifications))
        {
            return;   // a profile that can't be read has its own message; the default is on
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(batch.Identity)), 0, 8);
        var item = ItemKey.From("WAIT-" + hash);
        var notice = new DeskNotice(batch.Identity, InstanceAddress.From(item.Value + "/waiting/1"), item, NoticeClass.Interrupt,
            batch.CardTitle is { } title ? Name(title) + " waits for you." : Text(batch.Count, [.. batch.Boards.Select(Name)], batch.Unboarded),
            batch.At, DeepLink: batch.DeepLink, ItemTitle: "Waiting for you");
        try
        {
            _ = await notices.Send(notice, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // the row stays in Needs You
        }
    }

    /// <summary>The banner's sentence.</summary>
    /// <param name="count">How many rows wait.</param>
    /// <param name="boards">The names of their boards.</param>
    /// <param name="unboarded">How many rows are on none of them.</param>
    /// <returns>The sentence.</returns>
    internal static string Text(int count, IReadOnlyList<string> boards, int unboarded)
    {
        var what = count == 1 ? "Something waits for you" : string.Create(CultureInfo.InvariantCulture, $"{count} things wait for you");
        if (boards.Count == 0)
        {
            return what + ".";
        }

        var where = unboarded > 0 ? ", some on the" : " on the";
        if (boards.Count == 1)
        {
            return $"{what}{where} board {boards[0]}.";
        }

        var more = boards.Count > MaxNames ? string.Create(CultureInfo.InvariantCulture, $" and {boards.Count - MaxNames} more") : string.Empty;
        return $"{what}{where} boards {string.Join(", ", boards.Take(MaxNames))}{more}.";
    }

    private string Name(string name) => SafeText.Clean(scrubber, name, MaxName);
}
