using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where the boards that a person opens and stars are kept.</summary>
/// <param name="Read">Reads them.</param>
/// <param name="Keep">Keeps them.</param>
internal sealed record KeptPicks(Func<BoardPicks> Read, Action<BoardPicks> Keep)
{
    /// <summary>Keeps them as long as the app runs.</summary>
    /// <returns>The place.</returns>
    internal static KeptPicks InMemory()
    {
        var picks = BoardPicks.None;
        return new KeptPicks(() => picks, next => picks = next);
    }
}
