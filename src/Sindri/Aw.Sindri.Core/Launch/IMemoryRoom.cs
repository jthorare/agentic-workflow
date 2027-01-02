namespace Aw.Sindri.Core.Launch;

/// <summary>Whether the computer has memory for one more agent (issue 7063). It remembers nothing: two that ask at once get the same answer.</summary>
public interface IMemoryRoom
{
    /// <summary>Why one more agent waits.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The sentence that says what it waits for; null when there is room, when the memory can't be read, or when the profile turned the check off.</returns>
    public ValueTask<string?> Waits(CancellationToken cancellationToken);
}
