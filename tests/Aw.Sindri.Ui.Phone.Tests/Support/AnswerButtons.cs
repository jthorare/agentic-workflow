using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Finds answer buttons on the screen by the name VoiceOver reads; a long answer wraps, so the button's content is not its text.</summary>
internal static class AnswerButtons
{
    /// <summary>The visible buttons with one of these names, in the order they are drawn.</summary>
    internal static List<Button> Named(Window window, params string[] names) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && names.Contains(AutomationProperties.GetName(b), StringComparer.Ordinal))];
}
