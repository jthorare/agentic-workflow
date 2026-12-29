using Avalonia.Automation;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Finds a control by the words VoiceOver reads first: its name may go on with its state, or with what it is about.</summary>
internal static class SpokenNames
{
    internal static bool Says(Control control, string words) =>
        AutomationProperties.GetName(control) is { } said && (string.Equals(said, words, StringComparison.Ordinal) || said.StartsWith(words + ", ", StringComparison.Ordinal));
}
