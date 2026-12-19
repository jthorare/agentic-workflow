using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>One computer in the phone's list. It holds nothing secret: the key, the pin and the credential live behind the link's own ports.</summary>
/// <param name="Computer">What the person typed.</param>
/// <param name="HasKey">True once the computer accepted this phone's key.</param>
/// <param name="LastConnected">When the phone was last connected to it, or null.</param>
public sealed record SavedComputer(Computer Computer, bool HasKey = false, DateTimeOffset? LastConnected = null);
