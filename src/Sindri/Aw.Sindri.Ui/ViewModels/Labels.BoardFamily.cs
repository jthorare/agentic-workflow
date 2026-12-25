using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    /// <summary>The note of a canceled subtask.</summary>
    internal const string BoardSubtaskNotCounted = "Canceled, not counted";

    /// <summary>The note of a subtask marked as a duplicate.</summary>
    internal const string BoardSubtaskDuplicate = "Duplicate, not counted";

    /// <summary>The tip on the count in the panel.</summary>
    public const string BoardSubtasksStored = "Counts the subtasks Sindri has stored. Older ones can be missing.";

    /// <summary>The foot of the panel's subtask list.</summary>
    public const string BoardSubtasksStay = "When all are done, the card says so. You move it yourself.";

    /// <summary>The count on a parent card.</summary>
    /// <param name="done">How many are done.</param>
    /// <param name="total">How many count.</param>
    /// <returns>"3 of 5 done".</returns>
    internal static string BoardSubtasksDone(int done, int total) => string.Create(CultureInfo.InvariantCulture, $"{done} of {total} done");

    /// <summary>The count with the time it was read.</summary>
    /// <param name="count">The count.</param>
    /// <param name="time">The time, HH:mm, with its date when it is not today.</param>
    /// <returns>"3 of 5 done · as of 10:01".</returns>
    internal static string BoardSubtasksAsOf(string count, string time) => $"{count} · as of {time}";

    /// <summary>The line of a subtask's card.</summary>
    /// <param name="parent">The parent's key.</param>
    /// <returns>"Part of ENG-1".</returns>
    internal static string BoardPartOf(string parent) => $"Part of {parent}";

    /// <summary>A subtask whose card is on another board.</summary>
    /// <param name="state">The state.</param>
    /// <param name="board">The board's name.</param>
    /// <returns>"Done · board Website".</returns>
    internal static string BoardSubtaskOn(string state, string board) => $"{state} · board {board}";
}
