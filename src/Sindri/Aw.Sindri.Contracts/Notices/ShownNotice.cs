namespace Aw.Sindri.Contracts.Notices;

/// <summary>A notice as it was shown.</summary>
public sealed record ShownNotice(string Id, DateTimeOffset Since);
