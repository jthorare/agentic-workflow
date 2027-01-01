using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>The words about a Mate that doesn't run or didn't start.</summary>
internal static class MateWords
{
    internal const string Stopped = "The Mate isn't running.";
    internal const string Starting = "Starting the Mate…";
    internal const string Switching = "Switching the Mate…";
    internal const string StillSwitching = "Your computer hasn't answered yet. It may still be switching the Mate.";
    internal const string StoppedTitle = "The Mate isn't running";
    internal const string UnsureTitle = "Can't tell if the Mate runs";
    internal const string NoChatTitle = "No chat with this Mate";
    internal const string StartToChat = "Start it to chat with it here.";
    internal const string Stale = "The Mate is left from before Sindri restarted and can't reach its tools yet. Sindri brings it back by itself; Restart does it now.";
    internal const string Slow = "This takes longer than usual.";
    internal const string StillStarting = "Your computer hasn't answered yet. It may still be starting the Mate.";
    internal const string StillRestarting = "Your computer hasn't answered yet. It may still be restarting the Mate.";
    internal const string WaitingTitle = "Waiting for your computer";
    internal const string Checking = "Checking…";
    internal const string NoLook = "No answer from your computer. Check that it is awake and that Sindri runs on it.";
    private const string NoAnswer = "No answer from your computer. This is what runs now.";

    /// <summary>Gets what a tap on a chip puts in the message box: the chip's words, and the message.</summary>
    internal static IReadOnlyList<(string Label, string Prompt)> Chips { get; } =
    [
        ("What needs me?", "What needs me right now? List each item with its card or pull request, the most urgent first."),
        ("What's running?", "What is each agent doing right now? Name the ones that are stuck and say why."),
        ("Since I left", "What changed since my last message? Keep it to what finished, what failed and what is waiting."),
        ("What's next?", "What should start next, and why? Propose it first. Don't start anything yet."),
    ];

    /// <summary>Why a start failed.</summary>
    /// <param name="error">The error.</param>
    /// <param name="cantTell">Whether Sindri could not tell what runs, so it did nothing.</param>
    /// <returns>The words.</returns>
    internal static string NotStarted(Error error, bool cantTell)
    {
        // why: a lost answer doesn't say the computer did nothing
        if (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            return NoAnswer;
        }

        return cantTell ? error.Message : "Couldn't start the Mate: " + error.Message;
    }
}
