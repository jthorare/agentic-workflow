using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>A message of the computer, read and ready to draw.</summary>
/// <param name="Message">The message.</param>
/// <param name="Picture">The picture of a frame; null for every other message.</param>
internal sealed record Heard(TerminalServerMessage Message, TerminalGrid? Picture)
{
    /// <summary>Reads the next message and its picture on a worker thread. A full screen is thousands of cells, and reading them would hold up a finger.</summary>
    /// <param name="messages">The link's messages.</param>
    /// <returns>The message, or null when the link has ended.</returns>
    internal static Task<Heard?> Next(IAsyncEnumerator<TerminalServerMessage> messages) => Task.Run(async () =>
    {
        if (!await messages.MoveNextAsync().ConfigureAwait(false))
        {
            return null;
        }

        var message = messages.Current;
        return new Heard(message, message.Kind == TerminalServerKind.Frame ? TerminalFrameParser.Parse(message.Rows, message.Status) : null);
    });
}
