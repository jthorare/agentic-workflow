namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words about a file given to an agent's terminal (issue 6083).</summary>
internal static partial class Labels
{
    /// <summary>A file on its way to Sindri.</summary>
    internal const string TerminalFileSending = "Sending the file…";
    internal const string TerminalFileTooBig = "The file is over 20 MB. Nothing was sent.";
    internal const string TerminalFileNotTyped = "The file is kept, but the terminal isn't connected. Paste it again.";
    internal const string TerminalFileUnread = "The file couldn't be read. Nothing was sent.";

    /// <summary>A file kept while the agent asks something; the files' names follow, and Copy gives the paths.</summary>
    internal const string TerminalFileHeld = "The file is kept. The agent may be asking something, so copy its path and paste it when the agent waits for you: ";

    /// <summary>A paste where the agent has ended.</summary>
    internal const string TerminalFileNoAgent = "No agent runs here. Resume brings it back. Nothing was sent.";

    /// <summary>A file given to a terminal that is not connected.</summary>
    internal const string TerminalFileNoTerminal = "This terminal can't take a file now. Nothing was sent.";
}
