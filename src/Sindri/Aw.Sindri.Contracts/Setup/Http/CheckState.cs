using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>A doctor check's verdict, shown as a word.</summary>
[JsonConverter(typeof(StrictEnumConverter<CheckState>))]
public enum CheckState
{
    /// <summary>Healthy.</summary>
    Ok,

    /// <summary>Needs attention (exit 1).</summary>
    Warn,

    /// <summary>Broken (exit 2).</summary>
    Fail,
}
