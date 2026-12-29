using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Finds answer buttons on the screen by the name VoiceOver reads; a long answer wraps, so the button's content is not its text.</summary>
internal static class AnswerButtons
{
    /// <summary>The visible buttons with one of these words, in the order they are drawn; the name may go on with what they answer.</summary>
    internal static List<Button> Named(Window window, params string[] names) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && names.Any(name => Says(AutomationProperties.GetName(b), name)))];

    private static bool Says(string? said, string words) =>
        said is not null && (string.Equals(said, words, StringComparison.Ordinal) || said.StartsWith(words + ", ", StringComparison.Ordinal));
}
