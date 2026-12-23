namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Which events can change the Reviews list or the Context map card (<see cref="HealthViewModel"/>, continued; #2775): hidden views re-read only after one of these.</summary>
internal sealed partial class HealthViewModel
{
    private long _reviewEvents;
    private long _mapEvents;

    /// <summary>How many review, connection, profile or repo events the stream has carried.</summary>
    internal long ReviewEvents => Interlocked.Read(ref _reviewEvents);

    /// <summary>How many map, code index or profile events the stream has carried.</summary>
    internal long MapEvents => Interlocked.Read(ref _mapEvents);

    private void CountViewEvents(string type)
    {
        if (type.StartsWith("review.", StringComparison.Ordinal)
            || type.StartsWith("connection.", StringComparison.Ordinal)
            || type.StartsWith("profile.", StringComparison.Ordinal)
            || type.StartsWith("repo.", StringComparison.Ordinal))
        {
            _ = Interlocked.Increment(ref _reviewEvents);
        }

        // why: "context.model.called" and "context.sources.synced" come by the hundred and never change how the map was published (#5996)
        if (type.StartsWith("context.map.", StringComparison.Ordinal)
            || type.StartsWith("map.", StringComparison.Ordinal)
            || type.StartsWith("codeindex.", StringComparison.Ordinal)
            || type.StartsWith("profile.", StringComparison.Ordinal))
        {
            _ = Interlocked.Increment(ref _mapEvents);
        }
    }
}
