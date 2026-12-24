using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>An <see cref="IGraphRunAnswerer"/> that delivers nothing and remembers the answers it was given.</summary>
public sealed class FakeGraphRunAnswerer : IGraphRunAnswerer
{
    private readonly ConcurrentQueue<GraphAnswer> _answers = new();

    /// <summary>The answers it was given, in order.</summary>
    public IReadOnlyList<GraphAnswer> Answers => [.. _answers];

    /// <summary>When set, every answer fails with this error.</summary>
    public Error? Fail { get; set; }

    /// <summary>The answer the workflow holds, as <see cref="Taken"/> tells it; null when it took none.</summary>
    public GraphAnswer? Held { get; set; }

    /// <summary>When set, the workflow can't be asked which answer it holds.</summary>
    public Error? FailTaken { get; set; }

    /// <inheritdoc/>
    public ValueTask<Result<GraphAnswer?>> Taken(GraphAnswer answer, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<GraphAnswer?>>(FailTaken is { } error ? error : Held);

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Answer(GraphAnswer answer, CancellationToken cancellationToken)
    {
        if (Fail is { } error)
        {
            return ValueTask.FromResult<Result<Unit>>(error);
        }

        _answers.Enqueue(answer);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
