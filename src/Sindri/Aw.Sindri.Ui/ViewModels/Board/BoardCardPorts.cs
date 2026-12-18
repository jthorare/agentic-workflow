using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a board card's actions call: Sindri's Open in Rex and the system's browser.</summary>
/// <param name="FocusRex">Asks Sindri to focus a Rex block; null when it did, else why not.</param>
/// <param name="OpenLink">Opens an https link in the system's browser; true when the system took it.</param>
internal sealed record BoardCardPorts(Func<string, CancellationToken, Task<Error?>> FocusRex, Func<Uri, CancellationToken, Task<bool>> OpenLink);
