using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Ids;

/// <summary>Wraps a DeviceId so the JSON tests can send a missing or null property.</summary>
public sealed record DeviceIdHolder(DeviceId Id);
