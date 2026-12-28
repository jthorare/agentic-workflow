namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A button that opens a web page.</summary>
/// <param name="Label">Its words.</param>
/// <param name="Address">The page, always https.</param>
internal sealed record CardLink(string Label, Uri Address)
{
    /// <summary>Gets what a screen reader says: the words on the button first, so that Voice Control finds what it sees, then the address.</summary>
    public string Spoken => Plain(Address) is var address && string.Equals(Label, address, StringComparison.Ordinal) ? address : $"{Label}, {address}";

    /// <summary>A page's host in its ASCII form, so that a look-alike letter shows, with its port when that isn't the usual one.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The host.</returns>
    internal static string Host(Uri page) => page.IsDefaultPort ? page.IdnHost : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{page.IdnHost}:{page.Port}");

    /// <summary>A page's address as it is shown and read out.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The address, with the host in its ASCII form.</returns>
    internal static string Plain(Uri page) => string.Concat(page.Scheme, "://", Host(page), page.PathAndQuery, page.Fragment);
}
