namespace Aw.Sindri.Tests.Tunnel;

/// <summary>One request a <see cref="TunnelHandler"/> saw.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Url">The full URL.</param>
/// <param name="Headers">The request headers, one 'Name: value' per line.</param>
/// <param name="Body">The body text, empty when there was none.</param>
internal sealed record SeenRequest(string Method, string Url, string Headers, string Body);
