namespace Aw.Sindri.Core.Sessions;

/// <summary>
/// The id of a Rex block or session (boards spec D6): 1 to 128 of ASCII letters, digits, '_', '.', ':' and '-', starting with a letter or digit, with no '..'. The one check every Rex id passes before it reaches a
/// command line or a state file read: the hook's REX_BLOCK pattern, the fleet state reader and FocusRexSession share it.
/// </summary>
public static class RexBlockId
{
    /// <summary>The longest id.</summary>
    public const int MaxLength = 128;

    /// <summary>True when <paramref name="value"/> is a well-formed Rex id.</summary>
    /// <param name="value">The text, or null.</param>
    /// <returns>Whether it is an id.</returns>
    public static bool IsValid(string? value)
    {
        if (value is null || value.Length is 0 or > MaxLength || !char.IsAsciiLetterOrDigit(value[0]) || value.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.' or ':' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
