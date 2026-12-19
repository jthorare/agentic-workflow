namespace Aw.Sindri.Ui.Platform;

/// <summary>The one rule for an ssh host the app accepts: the 'sindri remote' commands' own (it names a folder and is one argv element).</summary>
public static class RemoteHostName
{
    private const int Longest = 253;

    /// <summary>Whether <paramref name="text"/> can name a host: 1 to 253 letters, digits, '.', '_', '@' and '-', not starting with '-', '.' or '@'.</summary>
    /// <param name="text">What the person typed or picked.</param>
    /// <returns>True when it is a valid host.</returns>
    public static bool IsValid(string? text) =>
        text is { Length: > 0 and <= Longest }
        && text[0] is not ('-' or '.' or '@')
        && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '@' or '-');
}
