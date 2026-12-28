namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where the start form's prompt is kept, so that closing the app doesn't lose it.</summary>
/// <param name="Read">Gives what was kept, or an empty text.</param>
/// <param name="Write">Keeps a text; an empty one forgets it.</param>
internal sealed record KeptPrompt(Func<string> Read, Action<string> Write)
{
    /// <summary>Makes a place that lasts as long as the app, for where nothing is saved.</summary>
    /// <returns>The place.</returns>
    internal static KeptPrompt InMemory()
    {
        var text = string.Empty;
        return new KeptPrompt(() => text, next => text = next);
    }
}
