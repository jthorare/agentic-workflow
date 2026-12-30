namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>An intercepted workshop request presented to the chaos schedule engine.</summary>
/// <param name="Method">HTTP or transport method (for example POST, GET).</param>
/// <param name="Path">Request path (for example /api/orders).</param>
/// <param name="Origin">Optional full origin URI used for D5 trust classification.</param>
/// <param name="RoutedThroughProxy">True when the request passed through the local workshop proxy.</param>
public sealed record ChaosRequest(
    string Method,
    string Path,
    Uri? Origin = null,
    bool RoutedThroughProxy = true);
