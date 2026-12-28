using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    /// <summary>The most characters Sindri takes for one standing instructions text.</summary>
    internal const int InstructionsLimit = 4000;

    internal const string InstructionsSection = "Instructions";
    internal const string InstructionsTitle = "Standing instructions";
    internal const string InstructionsIntro = "Sindri adds your text to what it tells an agent when it starts one: the Mate, a card's agent and each workflow step that doesn't run a skill. A running agent doesn't see a change. A text grants no permission.";
    internal const string InstructionsAllHeading = "For all agents";
    internal const string InstructionsBoardHeading = "For one board";
    internal const string InstructionsBoardIntro = "Added for the agents Sindri starts on this board's cards, after the text for all agents. Where the two disagree, the board's text wins.";
    internal const string InstructionsBoardPicker = "Board";
    internal const string InstructionsNoBoards = "You have no board yet.";
    internal const string InstructionsAllName = "Text for all agents";
    internal const string InstructionsSave = "Save";
    internal const string InstructionsDiscard = "Discard changes";
    internal const string InstructionsSaving = "Saving…";
    internal const string InstructionsSaved = "Saved";
    internal const string InstructionsRemoved = "Removed";
    internal const string InstructionsNotSaved = "Not saved. Your text stays here until you quit the app.";
    internal const string InstructionsChangedElsewhere = "Changed outside this page. This is the new text.";
    internal const string InstructionsConflict = "The saved text was changed outside this page. Nothing is overwritten. The saved text now:";
    internal const string InstructionsConflictEmpty = "(no text: it was removed)";
    internal const string InstructionsKeepMine = "Replace it with mine";
    internal const string InstructionsUseTheirs = "Use the saved text";
    internal const string InstructionsDown = "Sindri is not running.";
    internal const string InstructionsSaveDown = "Not saved: Sindri is not running. Your text stays here.";
    internal const string InstructionsOlder = "This Sindri has no standing instructions. Update it.";
    internal const string InstructionsReading = "Reading…";

    /// <summary>The accessible name of a board's text box.</summary>
    internal static string InstructionsBoardName(string board) => "Text for board " + board;

    /// <summary>A button's accessible name: what it does and to which text.</summary>
    internal static string InstructionsAction(string action, string name) => action + ": " + name;

    /// <summary>A board that is gone but still has unsaved text, in the picker.</summary>
    internal static string InstructionsRemovedBoard(string board) => board + " (removed)";

    /// <summary>The line after a chosen board disappeared with nothing typed.</summary>
    internal static string InstructionsBoardGone(string board) => "The board " + board + " was removed.";

    /// <summary>The boards, not shown now, that hold text nobody saved.</summary>
    internal static string InstructionsKeptFor(string boards) => "Not saved yet: " + boards + ".";

    /// <summary>The length line under a box.</summary>
    internal static string InstructionsCount(int length, bool over) =>
        string.Create(CultureInfo.InvariantCulture, $"{length:N0} of {InstructionsLimit:N0} characters") + (over ? ": too long to save" : string.Empty);

    /// <summary>Why a save did not happen.</summary>
    internal static string InstructionsSaveFailed(Error error) => "Not saved. " + error.Message;

    /// <summary>Why the picker may be missing boards or show old names.</summary>
    internal static string InstructionsBoardsFailed(Error error) => "The list of boards can't be read. " + error.Message;

    /// <summary>Why the texts can't be read.</summary>
    internal static string InstructionsReadFailed(Error error) => "The standing instructions can't be read. " + error.Message;
}
