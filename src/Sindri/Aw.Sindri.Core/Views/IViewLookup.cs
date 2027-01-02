using Aw.Kernel;

namespace Aw.Sindri.Core.Views;

/// <summary>Read one projected row by key.</summary>
public interface IViewLookup
{
    /// <summary>The row under <paramref name="key"/> in <paramref name="view"/>, or null.</summary>
    /// <typeparam name="TRow">The row record.</typeparam>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="key">The row's key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The row, if any.</returns>
    public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class;
}
