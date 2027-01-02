namespace Aw.Sindri.Contracts.Notices;

/// <summary>POST /sindri/needs-you/notices/clear.</summary>
public sealed record ClearNoticesBody(IReadOnlyList<ShownNotice> Notices);
