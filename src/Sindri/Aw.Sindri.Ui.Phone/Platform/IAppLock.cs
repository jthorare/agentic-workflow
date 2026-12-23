namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: the phone's own check that its owner is holding it (Face ID, Touch ID or the passcode).</summary>
public interface IAppLock
{
    /// <summary>The <see cref="Name"/> of a phone that has only its passcode to ask for now.</summary>
    public const string Passcode = "passcode";

    /// <summary>Gets a value indicating whether the phone can check at all: false when it has no passcode.</summary>
    public bool IsAvailable { get; }

    /// <summary>Gets what the phone calls its check now, such as 'Face ID'. It changes when the owner sets one up or iOS turns it off for a while.</summary>
    public string Name { get; }

    /// <summary>Asks the owner. Any end but a yes is false: a cancel, a failure, a check that isn't there.</summary>
    /// <param name="method">What the person tapped.</param>
    /// <param name="reason">What a yes is for, in words. The phone shows it with the question, so it is never empty.</param>
    /// <param name="cancellationToken">Ends the question.</param>
    /// <returns>True when the owner passed.</returns>
    public Task<bool> Unlock(UnlockMethod method, string reason, CancellationToken cancellationToken);
}
