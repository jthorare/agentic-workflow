namespace Aw.Sindri.Ui.Api.Notices;

/// <summary>POST /sindri/needs-you/notices/clear.</summary>
internal sealed record ClearNoticesBody(IReadOnlyList<ShownNotice> Notices);
