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

    /// <summary>A launch's folder: its card's, else its own.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="card">The card its run works for, or null.</param>
    /// <returns>The owner.</returns>
    public static string OfLaunch(LaunchId launch, BoardCardId? card) => card is { } own ? own.Value : launch.Value;
}
