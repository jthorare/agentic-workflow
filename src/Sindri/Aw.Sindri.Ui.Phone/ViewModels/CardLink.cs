namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A button for a link.</summary>
/// <param name="Label">Its words.</param>
/// <param name="Address">An https page, or in a chat a file or a web address of the computer.</param>
internal sealed record CardLink(string Label, Uri Address)
{
    /// <summary>Gets what a screen reader says: the words on the button first, so that Voice Control finds what it sees, then the address.</summary>
    public string Spoken => Plain(Address) is var address && string.Equals(Label, address, StringComparison.Ordinal) ? address : $"{Label}, {address}";

    /// <summary>Whether an address means something only on the computer: a file, or a server that listens to the computer itself.</summary>
    /// <param name="address">The address.</param>
    /// <returns>True when the phone can't open it.</returns>
    internal static bool IsOnComputer(Uri address) => address.IsFile || address.IsLoopback
        || string.Equals(address.Host, "0.0.0.0", StringComparison.Ordinal) || address.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);

    /// <summary>A page's host in its ASCII form, so that a look-alike letter shows, with its port when that isn't the usual one.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The host.</returns>
    internal static string Host(Uri page) => page.IsDefaultPort ? page.IdnHost : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{page.IdnHost}:{page.Port}");

    /// <summary>A page's address as it is shown and read out.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The address, with the host in its ASCII form.</returns>
    internal static string Plain(Uri page) => string.Concat(page.Scheme, "://", Host(page), page.PathAndQuery, page.Fragment);
}
