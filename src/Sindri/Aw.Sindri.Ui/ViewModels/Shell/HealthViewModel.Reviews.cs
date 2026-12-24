namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Which events can change the Reviews list, the Context map card or the setup list (<see cref="HealthViewModel"/>, continued; #2775): hidden views re-read only after one of these.</summary>
internal sealed partial class HealthViewModel
{
    private long _reviewEvents;
    private long _mapEvents;
    private long _setupEvents;

    /// <summary>How many review, connection, profile or repo events the stream has carried.</summary>
    internal long ReviewEvents => Interlocked.Read(ref _reviewEvents);

    /// <summary>How many map, code index or profile events the stream has carried.</summary>
    internal long MapEvents => Interlocked.Read(ref _mapEvents);

    /// <summary>How many events that can change the setup list the stream has carried: the ones Sindri's event catalog names for it (setup, repo, MCP and recipe registration events, a job that waits or resumes) and profile events.</summary>
    internal long SetupEvents => Interlocked.Read(ref _setupEvents);

    /// <summary>True when the last status said the views are behind the ledger (stalled, rebuilding or catching up): a read now may not show the newest events yet.</summary>
    internal bool AreViewsBehind { get; private set; }

    private static bool ChangesSetup(string type) =>
        type.StartsWith("setup.", StringComparison.Ordinal)
        || type.StartsWith("repo.", StringComparison.Ordinal)
        || type.StartsWith("profile.", StringComparison.Ordinal)
        || type.StartsWith("mcp.", StringComparison.Ordinal)
        || type.StartsWith("recipe.registration.", StringComparison.Ordinal)
        || string.Equals(type, "job.waiting", StringComparison.Ordinal)
        || string.Equals(type, "job.resumed", StringComparison.Ordinal);

    private void CountSetupEvent(string type)
    {
        if (ChangesSetup(type))
        {
            _ = Interlocked.Increment(ref _setupEvents);
        }
    }

    private void CountViewEvents(string type)
    {
        CountSetupEvent(type);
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
