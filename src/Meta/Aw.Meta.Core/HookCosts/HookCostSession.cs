namespace Aw.Meta.Core.HookCosts;

/// <summary>The names a hook cost file can have.</summary>
public static class HookCostSession
{
    /// <summary>The file of the calls with no session id.</summary>
    public const string NoSession = "_nosid";

    private const int MaxLength = 128;

    /// <summary>Whether <paramref name="name"/> is a session id the hooks write a file for (the retry guard's rule), or <see cref="NoSession"/>.</summary>
    /// <param name="name">The file's name without .jsonl.</param>
    /// <returns>Whether a file of that name is read.</returns>
    public static bool IsValid(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (string.Equals(name, NoSession, StringComparison.Ordinal))
        {
            return true;
        }

        return name.Length is > 0 and <= MaxLength && char.IsAsciiLetterOrDigit(name[0]) && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
    }
}
