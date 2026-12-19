namespace Aw.RemoteLink.Core;

/// <summary>The answer to 'GET /sindri/ping' sent with the credential.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Pid">The Sindri's process id, for <see cref="CheckKind.Ok"/>.</param>
/// <param name="Epoch">The Sindri's start epoch, for <see cref="CheckKind.Ok"/>.</param>
public sealed record CheckAnswer(CheckKind Kind, long Pid = 0, long Epoch = 0);
