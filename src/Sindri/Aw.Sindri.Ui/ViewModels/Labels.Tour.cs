using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

internal static partial class Labels
{
    internal const string TourTitle = "Welcome to Sindri";
    internal const string TourNext = "Next";
    internal const string TourDone = "Done";
    internal const string TourBack = "Back";
    internal const string TourSkip = "Skip";
    internal const string TourKeyboardHint = "← / → steps · 1–5 jump · Esc skips";
    internal const string TourPaletteLabel = "Take the tour";
    internal const string TourSettingsHeading = "First tour";
    internal const string TourSettingsNote = "Walk through the board, a card, the Mate, and Needs You in five short steps.";
    internal const string TourStart = "Take the tour";

    internal static string TourStepOf(int step, int total) => string.Create(CultureInfo.InvariantCulture, $"Step {step} of {total}");
    internal static string TourDotName(int step, string title) => string.Create(CultureInfo.InvariantCulture, $"Step {step}: {title}");
    internal static string TourAnnounce(int step, int total, string title) => string.Create(CultureInfo.InvariantCulture, $"Step {step} of {total}: {title}");
    internal static string TourPaletteKey => OperatingSystem.IsMacOS() ? "⌘K" : "Ctrl+K";
    internal static string TourMateKey => OperatingSystem.IsMacOS() ? "⌘⇧M" : "Ctrl+Shift+M";

    internal static (string Id, string Title, string Body, string Shortcut, string Note)[] TourSteps() =>
    [
        ("welcome", TourTitle, "Five short steps show how boards, cards, the Mate, and Needs You work together.", TourPaletteKey, "Open the command palette from any page"),
        ("board", "The board", "Columns track work from Backlog to Done. Columns with a workflow start an agent when a card arrives.", "G B", "Open Work on the board"),
        ("card", "Each card", "A card holds its issue, pull request, status, and live agent. Open a card to read its terminal or send a reply.", "Enter", "Open the selected card"),
        ("mate", "The Mate", "One coordinator watches every board and pull request for you. Open its drawer anywhere to ask or steer.", TourMateKey, "Toggle the Mate drawer"),
        ("needs-you", "Needs You", "Questions, failed runs, and reviews waiting for you land on Home. Answer in place and keep everything moving.", "G H", "Go to Home"),
    ];
}
