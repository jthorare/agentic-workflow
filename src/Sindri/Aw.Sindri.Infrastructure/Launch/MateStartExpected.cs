namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// One start of the Mate that is under way (<see cref="MateFolder.ExpectStart"/>). When it is known that no new session was made, <see cref="PutBack"/>
/// restores the two files, so a Mate that still stands is typed to as before.
/// </summary>
internal sealed class MateStartExpected(string note, string report)
{
    private readonly bool _hadNote = File.Exists(note);
    private readonly bool _hadReport = File.Exists(report);

    /// <summary>The arguments that make the agent report its start.</summary>
    internal IReadOnlyList<string> Arguments { get; set; } = [];

    /// <summary>Makes the two files as they were before the start.</summary>
    internal void PutBack()
    {
        Restore(note, _hadNote);
        Restore(report, _hadReport);
    }

    private static void Restore(string path, bool there)
    {
        try
        {
            if (!there)
            {
                File.Delete(path);
            }
            else if (!File.Exists(path))
            {
                File.Create(path).Dispose();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // boundary: the start has already failed with its own reason
        }
    }
}
