using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Connections.Http;

/// <summary>Where a connection stands. Wire names: 'connected', 'needs-sign-in', 'error'.</summary>
[JsonConverter(typeof(StrictEnumConverter<ConnectionStatus>))]
public enum ConnectionStatus
{
    /// <summary>The secret is stored and last worked.</summary>
    Connected,

    /// <summary>The owner has to sign in again.</summary>
    NeedsSignIn,

    /// <summary>The last use or test failed for another reason (see the status reason).</summary>
    Error,
}
