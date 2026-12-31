using Aw.Kernel;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What was made of a whole view's rows, kept while the view's mark stays the same (issue 6000). Each read asks for the mark, one small query: a write or a removal moves it, and the next read lists the rows again.</summary>
/// <typeparam name="T">What is made of the rows.</typeparam>
/// <param name="view">The view.</param>
/// <param name="fresh">Reads the view now.</param>
internal sealed class KeptViewRead<T>(string view, Func<IBoardViewReader, CancellationToken, ValueTask<Result<T>>> fresh)
    where T : class
{
    private Kept? _kept;

    /// <summary>What the view's rows make, kept or read now.</summary>
    /// <param name="views">The views.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The value, or the error of a read.</returns>
    internal async ValueTask<Result<T>> Read(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var mark = await views.Mark(view, cancellationToken).ConfigureAwait(false);
        if (mark.IsError)
        {
            return mark.Error;
        }

        if (Volatile.Read(ref _kept) is { } kept && string.Equals(kept.Mark, mark.Value, StringComparison.Ordinal))
        {
            return kept.Value;
        }

        var read = await fresh(views, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read;
        }

        // why: the rows were read after the mark, so a write in between makes them newer than it; they are kept only when the mark did not move
        var after = await views.Mark(view, cancellationToken).ConfigureAwait(false);
        if (after.IsSuccess && string.Equals(after.Value, mark.Value, StringComparison.Ordinal))
        {
            Volatile.Write(ref _kept, new Kept(mark.Value, read.Value));
        }

        return read;
    }

    private sealed record Kept(string Mark, T Value);
}
