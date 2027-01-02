using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>How a background service's run ended; written as 'ok' or 'failed'.</summary>
[JsonConverter(typeof(StrictEnumConverter<ServiceOutcome>))]
public enum ServiceOutcome
{
    /// <summary>The run succeeded.</summary>
    [JsonStringEnumMemberName("ok")]
    Ok,

    /// <summary>The run failed: an error, an exception, or a service this build doesn't have.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,
}
