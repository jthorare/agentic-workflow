namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Where Apple delivers this phone's notifications. It names one phone, so it is never written out.</summary>
/// <param name="Token">Apple's device token, as hex.</param>
/// <param name="Environment">'sandbox' or 'production'.</param>
public sealed record PushAddress(string Token, string Environment)
{
    /// <summary>The token stays out of the text.</summary>
    /// <returns>The name of the record.</returns>
    public override string ToString() => nameof(PushAddress);
}
