using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the board's top line (<see cref="Labels"/>, continued; issue 6076).</summary>
internal static partial class Labels
{
    /// <summary>The line when no card waits.</summary>
    public const string BoardTopNobody = "Nothing needs you";

    /// <summary>The button of a question.</summary>
    internal const string BoardTopAnswer = "Answer";

    /// <summary>The button of any other waiting card.</summary>
    internal const string BoardTopOpen = "Open";

    /// <summary>After the title: asked without a question to show.</summary>
    internal const string BoardTopAsksForYou = " asks for you";

    /// <summary>After the title: its pull request is left behind.</summary>
    internal const string BoardTopLeftBehind = " is left behind";

    /// <summary>The button that opens the board's settings.</summary>
    public const string BoardTopSettings = "Settings";

    /// <summary>The name of the menu button.</summary>
    public const string BoardTopMenuName = "More board actions";

    /// <summary>After the title: the question.</summary>
    internal static string BoardTopAsks(string question) => " asks: " + question;

    /// <summary>"2 more".</summary>
    internal static string BoardTopMore(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} more");

    /// <summary>"+2".</summary>
    internal static string BoardTopMoreShort(int count) => string.Create(CultureInfo.InvariantCulture, $"+{count}");

    /// <summary>"2 running · 9 open".</summary>
    internal static string BoardTopFacts(int running, int open) => string.Create(CultureInfo.InvariantCulture, $"{running} running · {open} open");

    public const string BoardSettingsNameTitle = "BOARD NAME";
    public const string BoardSettingsNamePrompt = "Board name";
    public const string BoardSettingsNameSave = "Rename";
    internal const string BoardSettingsNameSaved = "Board renamed.";
    public const string BoardSettingsIconTitle = "BOARD ICON";
    public const string BoardSettingsIconPrompt = "Emoji or symbol";
    public const string BoardSettingsIconSave = "Set icon";
    public const string BoardSettingsIconClear = "Clear";
    public const string BoardSettingsColumnsTitle = "COLUMNS";
    public const string BoardSettingsNewColumnPrompt = "New column name";
    public const string BoardSettingsAddColumn = "Add";
    public const string BoardSettingsSaveColumns = "Save columns";
    public const string BoardSettingsColumnName = "Column name";
    public const string BoardSettingsColumnUp = "Move column up";
    public const string BoardSettingsColumnDown = "Move column down";
    public const string BoardSettingsColumnRemove = "Remove column";
    internal const string BoardSettingsIconSaved = "Board icon updated.";
    internal const string BoardSettingsIconCleared = "Board icon cleared.";
    internal const string BoardSettingsColumnsSaved = "Columns updated.";
}
