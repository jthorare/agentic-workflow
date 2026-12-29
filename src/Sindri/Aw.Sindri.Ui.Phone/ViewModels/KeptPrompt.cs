using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where the start form's prompt and a start under way are kept, so that closing the app loses neither.</summary>
/// <param name="Read">Gives the kept prompt, or an empty text.</param>
/// <param name="Write">Keeps a prompt; an empty one forgets it.</param>
/// <param name="Sent">Gives the start that was sent and not settled, or null.</param>
/// <param name="Keep">Keeps a sent start; null forgets it.</param>
internal sealed record KeptPrompt(Func<string> Read, Action<string> Write, Func<SentStart?> Sent, Action<SentStart?> Keep)
{
    /// <summary>Gets what keeps a prompt that still waits to be written, before it returns.</summary>
    internal Action Flush { get; init; } = static () => { };

    /// <summary>Makes a place that lasts as long as the app, for where nothing is saved.</summary>
    /// <returns>The place.</returns>
    internal static KeptPrompt InMemory()
    {
        var text = string.Empty;
        SentStart? sent = null;
        return new KeptPrompt(() => text, next => text = next, () => sent, next => sent = next);
    }
}
