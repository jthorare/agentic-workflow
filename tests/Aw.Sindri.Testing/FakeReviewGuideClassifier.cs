using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Testing;

/// <summary>Deterministic test double for <see cref="IReviewGuideClassifier"/> (never reads Judge config, Keychain, or the network).</summary>
public sealed class FakeReviewGuideClassifier(Func<ReviewGuideInput, ReviewGuide?>? handler = null, string? model = null) : IReviewGuideClassifier
{
    /// <summary>The model name reported to the cache.</summary>
    public string? Model { get; set; } = model;

    /// <summary>How many times <see cref="Classify"/> was called.</summary>
    public int Calls { get; private set; }

    /// <summary>The most recent input passed to <see cref="Classify"/>.</summary>
    public ReviewGuideInput? LastInput { get; private set; }

    /// <summary>The delegate returning the guide (defaults to null).</summary>
    public Func<ReviewGuideInput, ReviewGuide?> Handler { get; set; } = handler ?? (static _ => null);

    /// <inheritdoc />
    public ValueTask<ReviewGuide?> Classify(ReviewGuideInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        Calls++;
        LastInput = input;
        return ValueTask.FromResult(Handler(input));
    }
}
