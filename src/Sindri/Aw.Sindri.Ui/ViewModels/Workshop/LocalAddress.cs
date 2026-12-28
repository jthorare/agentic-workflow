namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Which addresses the Workshop opens: web pages of this computer, and nothing else.</summary>
internal static class LocalAddress
{
    /// <summary>Reads what a person typed; without a scheme it is http.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The address, local or not; null when it is none.</returns>
    internal static Uri? Read(string text) => throw new NotSupportedException(text);

    /// <summary>True for an http or https address of this computer: localhost, 127.0.0.1 or [::1].</summary>
    /// <param name="address">The address.</param>
    /// <returns>Whether it is local.</returns>
    internal static bool IsLocal(Uri address) => throw new NotSupportedException(address.Scheme);

    /// <summary>The address as a person would type it: no http:// and no lone slash at the end.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The words.</returns>
    internal static string Words(Uri address) => throw new NotSupportedException(address.Scheme);
}
