using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>What the person chose in the phone's settings while a frame is taken: the appearance and the text size.</summary>
[JsonConverter(typeof(StrictEnumConverter<IosLook>))]
public enum IosLook
{
    /// <summary>Light, with the phone's own text size.</summary>
    [JsonStringEnumMemberName("light")]
    Light,

    /// <summary>Light, with large text.</summary>
    [JsonStringEnumMemberName("light-large")]
    LightLarge,

    /// <summary>Dark, with the phone's own text size.</summary>
    [JsonStringEnumMemberName("dark")]
    Dark,

    /// <summary>Dark, with large text.</summary>
    [JsonStringEnumMemberName("dark-large")]
    DarkLarge,
}
