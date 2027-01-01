namespace Aw.Sindri.Core.PhonePush;

/// <summary>Where Apple reaches one phone. It opens nothing, but it names one phone, so it is never printed.</summary>
/// <param name="DeviceToken">Apple's address for the app on this phone, in hexadecimal.</param>
/// <param name="Environment">Which server knows it.</param>
public sealed record PushAddress(string DeviceToken, PushEnvironment Environment)
{
    /// <summary>The device's stored alert preferences.</summary>
    public PushCategories Categories { get; init; } = new();

    /// <summary>Names the server only.</summary>
    /// <returns>Text without the address.</returns>
    public override string ToString() => $"push address ({Environment})";
}
