using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>How the iPhone Duo is held while a frame is taken.</summary>
[JsonConverter(typeof(StrictEnumConverter<IosPose>))]
public enum IosPose
{
    /// <summary>Folded: the outer screen.</summary>
    [JsonStringEnumMemberName("closed")]
    Closed,

    /// <summary>Unfolded and held wide: the inner screen.</summary>
    [JsonStringEnumMemberName("open")]
    Open,
}
