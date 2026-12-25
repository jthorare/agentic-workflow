namespace Aw.Sindri.Ui.Api;

/// <summary>The banner switch, as GET and POST /sindri/notifications carry it.</summary>
/// <param name="Banners">True when a banner says that something waits.</param>
internal sealed record BannersView(bool Banners);
