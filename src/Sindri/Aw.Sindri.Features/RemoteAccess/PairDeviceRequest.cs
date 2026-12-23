using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// A device presents a pair code (POST /app/pair on the remote port). An issue, like the other one-time values: it answers the device's credential once and appends
/// no domain event; its 'command.handled' row records the attempt and, when it failed, SND-REMOTE-002.
/// </summary>
/// <param name="Code">The code as typed or scanned.</param>
/// <param name="Name">What the person calls the device, or null.</param>
internal sealed record PairDeviceRequest(string? Code, string? Name) : IIssue<PairDeviceResponse>;
