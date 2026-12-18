using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.GetDigest;

/// <summary>Reads the newest daily digest and when the next one is due (GET /sindri/digest, 'sindri digest'; issue 5255).</summary>
internal sealed record GetDigestRequest : IQuery<GetDigestResponse>;
