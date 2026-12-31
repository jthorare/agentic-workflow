using System.Net;

namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>What came back: the status and the body, which is empty when it was over the size limit.</summary>
/// <param name="Status">The status code.</param>
/// <param name="Body">The body.</param>
internal sealed record HttpAnswer(HttpStatusCode Status, byte[] Body);
