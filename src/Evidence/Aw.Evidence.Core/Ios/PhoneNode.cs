using Aw.Evidence.Core.Geometry;

namespace Aw.Evidence.Core.Ios;

/// <summary>One element of the app's tree, as 'aw-ui-driver tree' prints it. Bounds are points from the top left of the screen.</summary>
/// <param name="Type">The control's type.</param>
/// <param name="Name">The automation name or x:Name.</param>
/// <param name="Text">The text it shows.</param>
/// <param name="Visible">Whether it and everything above it is shown.</param>
/// <param name="Enabled">Whether it takes input.</param>
/// <param name="X">Left edge.</param>
/// <param name="Y">Top edge.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
/// <param name="Children">Its children, in drawing order.</param>
public sealed record PhoneNode(
    string Type, string? Name, string? Text, bool Visible, bool Enabled, double X, double Y, double Width, double Height, IReadOnlyList<PhoneNode> Children)
{
    private static readonly HashSet<string> _tappable = new(["ToggleSwitch", "CheckBox", "TextBox", "ListBoxItem", "ComboBox"], StringComparer.Ordinal);

    /// <summary>The element's rectangle.</summary>
    internal Box Box => new(X, Y, Width, Height);

    /// <summary>True for a control a person taps.</summary>
    internal bool IsTappable => Type.EndsWith("Button", StringComparison.Ordinal) || _tappable.Contains(Type);
}
