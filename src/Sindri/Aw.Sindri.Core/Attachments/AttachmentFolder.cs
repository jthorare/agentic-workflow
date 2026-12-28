using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Attachments;

/// <summary>Which folder holds whose files. The upload and the sandbox plan both ask here, so a launch's sandbox reads the folder its terminal writes to.</summary>
public static class AttachmentFolder
{
    /// <summary>The folder of the home Mate and of every session that works for no card and that Sindri didn't start. No sandbox is given it.</summary>
    public const string NoCard = "mate";

    /// <summary>The largest file that is kept.</summary>
    public const int MaxBytes = 20 * 1024 * 1024;

    /// <summary>The folder of a launch: its card's when it has one, else its own. A card whose name is another owner's folder has none.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="card">The card Sindri put on its run, or null.</param>
    /// <returns>The owner.</returns>
    public static string OfLaunch(LaunchId launch, BoardCardId? card) => card is { } held && IsCard(held) ? held.Value : launch.Value;

    /// <summary>Whether a card's name can be its folder: never the Mate's, never a launch's.</summary>
    /// <param name="card">The card.</param>
    /// <returns>True when it can.</returns>
    public static bool IsCard(BoardCardId card) =>
        !string.Equals(card.Value, NoCard, StringComparison.OrdinalIgnoreCase) && !card.Value.StartsWith("LCH-", StringComparison.OrdinalIgnoreCase);
}
