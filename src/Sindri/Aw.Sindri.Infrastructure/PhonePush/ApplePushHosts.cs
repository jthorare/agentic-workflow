namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>Apple's two push servers; a test names its own.</summary>
/// <param name="Production">For released builds.</param>
/// <param name="Sandbox">For development builds.</param>
internal sealed record ApplePushHosts(Uri Production, Uri Sandbox)
{
    internal static ApplePushHosts Apple { get; } = new(new Uri("https://api.push.apple.com"), new Uri("https://api.sandbox.push.apple.com"));
}
