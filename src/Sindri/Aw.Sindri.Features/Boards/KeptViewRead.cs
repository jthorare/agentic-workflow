using Aw.Kernel;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What was made of one or more views' rows, kept while every view's mark stays the same (issue 6000). Each read asks for the marks, small queries: a write or a removal moves one, and the next read lists the rows again.</summary>
/// <typeparam name="T">What is made of the rows.</typeparam>
/// <param name="fresh">Reads the views now.</param>
/// <param name="views">The views watched for changes.</param>
internal sealed class KeptViewRead<T>(Func<IViewReader, CancellationToken, ValueTask<Result<T>>> fresh, params string[] views)
    where T : class
{
    private Kept? _kept;

    /// <summary>What the views' rows make, kept or read now.</summary>
    /// <param name="reader">The views.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The value, or the error of a read.</returns>
    internal async ValueTask<Result<T>> Read(IViewReader reader, CancellationToken cancellationToken)
    {
        var mark = await MarkOf(reader, cancellationToken).ConfigureAwait(false);
        if (mark.IsError)
        {
            return mark.Error;
        }

        if (Volatile.Read(ref _kept) is { } kept && string.Equals(kept.Mark, mark.Value, StringComparison.Ordinal))
        {
            return kept.Value;
        }

        var read = await fresh(reader, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read;
        }

        // why: the rows were read after the mark, so a write in between makes them newer than it; they are kept only when the mark did not move
        var after = await MarkOf(reader, cancellationToken).ConfigureAwait(false);
        if (after.IsSuccess && string.Equals(after.Value, mark.Value, StringComparison.Ordinal))
        {
            Volatile.Write(ref _kept, new Kept(mark.Value, read.Value));
        }

        return read;
    }

    private async ValueTask<Result<string>> MarkOf(IViewReader reader, CancellationToken cancellationToken)
    {
        if (views.Length == 1)
        {
            return await reader.Mark(views[0], cancellationToken).ConfigureAwait(false);
        }

        var parts = new string[views.Length];
        for (var i = 0; i < views.Length; i++)
        {
            var mark = await reader.Mark(views[i], cancellationToken).ConfigureAwait(false);
            if (mark.IsError)
            {
                return mark.Error;
            }

            parts[i] = mark.Value;
        }

        return string.Join('|', parts);
    }

    private sealed record Kept(string Mark, T Value);
}
