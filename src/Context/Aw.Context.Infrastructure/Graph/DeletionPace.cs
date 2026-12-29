using Aw.Context.Infrastructure.Store;

namespace Aw.Context.Infrastructure.Graph;

/// <summary>How fast a deletion of versions goes.</summary>
/// <param name="Batch">How many edges or nodes one transaction takes.</param>
/// <param name="Pause">The wait after each batch.</param>
/// <param name="LogFull">True when the store's log is too large to go on.</param>
internal sealed record DeletionPace(int Batch, TimeSpan Pause, Func<bool> LogFull)
{
    /// <summary>
    /// True when the log is past <paramref name="limit"/> and stays so. The file keeps its size until a checkpoint truncates it,
    /// so one is asked for first: a reader in the way makes that fail.
    /// </summary>
    public static bool Full(ContextDatabase database, string log, long limit)
    {
        return TooLong() && (database.Upkeep().IsError || TooLong());

        bool TooLong() => new FileInfo(log) is { Exists: true } file && file.Length > limit;
    }
}
