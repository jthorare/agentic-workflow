namespace Aw.Sindri.Ui.ViewModels;

// an action id's words (§12.4): its label, or a humanised form of the id
internal static partial class Labels
{
    /// <summary>An action's label, keyed by its catalog id; an id the app has no label for shows a humanised form of it ("Some new thing"), never the raw "X:y".</summary>
    /// <param name="action">The action id.</param>
    /// <returns>The label.</returns>
    internal static string Action(string action) => _actions.TryGetValue(action, out var label) ? label : Humanise(action);

    /// <summary>True when the app has its own label for an action id (a catalog row without one shows a humanised id).</summary>
    /// <param name="action">The action id.</param>
    /// <returns>True when labelled.</returns>
    internal static bool HasLabel(string action) => _actions.ContainsKey(action);

    // "ApplyCommand:pause-all" -> "Apply command pause all": camel-case words split and lower-cased after the first, ':' and '-' as spaces.
    private static string Humanise(string action)
    {
        var words = new System.Text.StringBuilder();
        var previous = ' ';
        foreach (var c in action)
        {
            var separator = c is ':' or '-' or '_';
            if (char.IsUpper(c) && char.IsLower(previous))
            {
                _ = words.Append(' ');
            }

            _ = words.Append(separator ? ' ' : words.Length == 0 ? char.ToUpperInvariant(c) : char.IsUpper(c) ? char.ToLowerInvariant(c) : c);
            previous = c;
        }

        return words.ToString().Trim();
    }
}
