using Aw.Kernel;

namespace Aw.CodeIndex.Core.Embedding;

/// <summary>What the model answered. A model that fails is not a failed run: the vectors made so far are published and the layer names the failure.</summary>
/// <param name="Failure">Why it failed, or null.</param>
public sealed record ModelAnswer(Error? Failure)
{
    /// <summary>The model did what was asked.</summary>
    public static ModelAnswer Fine { get; } = new(Failure: null);
}
