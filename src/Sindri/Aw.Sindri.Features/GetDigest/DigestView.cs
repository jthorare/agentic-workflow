using Aw.Sindri.Core.Digests;

namespace Aw.Sindri.Features.GetDigest;

/// <summary>One delivered digest, as its reader may see it.</summary>
/// <param name="Due">The due time it was made for.</param>
/// <param name="At">When it was delivered.</param>
/// <param name="Since">The start of what it covers.</param>
/// <param name="Groups">The projects in name order, then the lines with no project.</param>
/// <param name="Omitted">How many more lines there were past the limit, or that the reader may not see.</param>
internal sealed record DigestView(DateTimeOffset Due, DateTimeOffset At, DateTimeOffset Since, IReadOnlyList<DigestGroup> Groups, int Omitted);
