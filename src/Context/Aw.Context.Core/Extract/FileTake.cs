namespace Aw.Context.Core.Extract;

/// <summary>Who gets the files of <see cref="IRepoReader.ReadEach"/>, and how much of each.</summary>
/// <param name="maxChars">The most characters of a file to hand over.</param>
/// <param name="take">Gets each path once, in the order asked, with its text, or null when that file can't be read. The next file is read after it returns, and it is never called after the read has ended.</param>
public sealed class FileTake(int maxChars, Action<string, string?> take)
{
    /// <summary>The most characters of a file to hand over.</summary>
    public int MaxChars { get; } = maxChars;

    /// <summary>Gets each path and its text.</summary>
    public Action<string, string?> Take { get; } = take;
}
