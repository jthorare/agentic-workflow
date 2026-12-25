using Aw.Context.Core.Models;
using Aw.Kernel;

namespace Aw.Context.Testing.Engine;

/// <summary>A model that answers like <paramref name="inner"/> but reports <paramref name="spent"/> input tokens for every call.</summary>
/// <param name="inner">The model that answers.</param>
/// <param name="spent">The tokens every answered call reports.</param>
public sealed class CostlyModel(IModelPort inner, int spent) : IModelPort
{
    /// <inheritdoc />
    public async ValueTask<Result<ModelAnswer>> Ask(ModelRequest request, CancellationToken cancellationToken)
    {
        var answer = await inner.Ask(request, cancellationToken).ConfigureAwait(false);
        return answer.IsError ? answer : new ModelAnswer(answer.Value.Text, spent, 0);
    }
}
