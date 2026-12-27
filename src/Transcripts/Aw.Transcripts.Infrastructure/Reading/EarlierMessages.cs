using Aw.Transcripts.Core.Messages;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>The messages of a transcript before a place.</summary>
internal static class EarlierMessages
{
    internal static ValueTask<SessionMessages?> Read(Stream stream, long before, int most, Func<ILineReader> lines, CancellationToken cancellationToken, int block = 64 * 1024, int budget = 4 * 1024 * 1024) =>
        throw new NotSupportedException();
}
