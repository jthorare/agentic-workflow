namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>Parses a workflow spec's <c language="text">concurrency</c> string into <see cref="GraphConcurrency"/>.</summary>
public static class GraphConcurrencyParser
{
    /// <summary>Maps <c language="text">queue</c> and <c language="text">unlimited</c>; any other value or null defaults to <see cref="GraphConcurrency.OnePerWorkflow"/>.</summary>
    /// <param name="mode">The spec's concurrency mode string.</param>
    /// <returns>The parsed concurrency mode.</returns>
    public static GraphConcurrency Parse(string? mode) => mode switch
    {
        "queue" => GraphConcurrency.Queue,
        "unlimited" => GraphConcurrency.Unlimited,
        _ => GraphConcurrency.OnePerWorkflow,
    };
}
