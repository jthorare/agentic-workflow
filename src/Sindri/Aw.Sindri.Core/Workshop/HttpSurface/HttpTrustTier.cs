namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>URL trust tier for a Workshop surface; Foreign is the safe default.</summary>
public enum HttpTrustTier
{
    /// <summary>Unowned external or unclassified host; duplicate webhook replay is refused.</summary>
    Foreign = 0,

    /// <summary>Configured preview host; duplicate webhook replay is still refused.</summary>
    Preview = 1,

    /// <summary>Loopback front-door world started and authenticated by Sindri.</summary>
    Owned = 2,
}
