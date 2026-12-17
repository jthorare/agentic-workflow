using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the System page's self-heal line and its toast (#5152).</summary>
internal static partial class Labels
{
    /// <summary>The System page's line while self-heal drafts are in the folder.</summary>
    /// <param name="count">How many drafts.</param>
    /// <param name="newestAt">When the newest was written, or null when the answer has no time.</param>
    /// <param name="folder">The drafts folder.</param>
    /// <returns>"Self-heal left 2 drafts · newest 2026-01-02 03:04 · /state/self-heal/drafts".</returns>
    internal static string SelfHealDrafts(int count, DateTimeOffset? newestAt, string folder)
    {
        var drafts = count == 1 ? "Self-heal left 1 draft" : string.Create(CultureInfo.InvariantCulture, $"Self-heal left {count} drafts");
        var newest = newestAt is { } at ? " · newest " + at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty;
        return drafts + newest + " · " + folder;
    }

    /// <summary>The line while Sindri can't list the drafts folder.</summary>
    /// <param name="folder">The drafts folder.</param>
    /// <returns>The words, then the folder.</returns>
    internal static string SelfHealUnreadable(string folder) => "Sindri can't read the self-heal drafts folder · " + folder;

    /// <summary>The toast when a draft is written while the app is open.</summary>
    /// <param name="folder">The drafts folder.</param>
    /// <returns>The words, then the folder.</returns>
    internal static string SelfHealToast(string folder) => "Self-heal couldn't fix Sindri and wrote a draft · " + folder;
}
