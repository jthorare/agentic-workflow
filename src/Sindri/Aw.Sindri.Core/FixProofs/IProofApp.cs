namespace Aw.Sindri.Core.FixProofs;

/// <summary>An app that runs for a proof. Disposing it stops it with everything it started.</summary>
public interface IProofApp : IAsyncDisposable
{
    /// <summary>Whether the same app still owns its listening port.</summary>
    public bool IsReady { get; }

    /// <summary>Where its page answers, on this computer.</summary>
    public Uri Address { get; }
}
