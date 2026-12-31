namespace Aw.Sindri.Contracts;

/// <summary>The banner switch, as GET and POST /sindri/notifications carry it.</summary>
/// <param name="Banners">True when a banner says that something waits.</param>
public sealed record BannersView(bool Banners);
