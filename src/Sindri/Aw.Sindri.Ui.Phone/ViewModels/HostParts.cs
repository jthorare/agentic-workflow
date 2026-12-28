namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a pasted ssh address names. A part the paste left out is null.</summary>
/// <param name="Host">The host name or address.</param>
/// <param name="User">The login name.</param>
/// <param name="Port">The ssh port.</param>
internal sealed record HostParts(string Host, string? User, int? Port);
