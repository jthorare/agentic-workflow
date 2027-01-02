using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Lint;

/// <summary>A deterministic sloppiness rule.</summary>
[JsonConverter(typeof(StrictEnumConverter<LintRule>))]
public enum LintRule
{
    /// <summary>Two elements' boxes overlap.</summary>
    [JsonStringEnumMemberName("overlap")]
    Overlap,

    /// <summary>Two left edges differ by 1 to 4 px.</summary>
    [JsonStringEnumMemberName("misaligned-edge")]
    MisalignedEdge,

    /// <summary>An element's right edge is past the viewport.</summary>
    [JsonStringEnumMemberName("phone-overflow")]
    PhoneOverflow,

    /// <summary>A long label is cut with an ellipsis.</summary>
    [JsonStringEnumMemberName("truncated-label")]
    TruncatedLabel,

    /// <summary>overflow:hidden with text clearly wider than the box.</summary>
    [JsonStringEnumMemberName("clipped")]
    Clipped,

    /// <summary>An interactive element without a hover or focus style.</summary>
    [JsonStringEnumMemberName("missing-hover-focus")]
    MissingHoverFocus,

    /// <summary>Text that is an unresolved placeholder (Loading…, undefined, null, NaN).</summary>
    [JsonStringEnumMemberName("unresolved-placeholder")]
    UnresolvedPlaceholder,

    /// <summary>A colour outside the allowed design-token values.</summary>
    [JsonStringEnumMemberName("non-token-color")]
    NonTokenColor,

    /// <summary>A control to tap is smaller than 44 points (ios-run).</summary>
    [JsonStringEnumMemberName("touch-target")]
    TouchTarget,

    /// <summary>A text's contrast with what is behind it is under 4.5:1 (ios-run).</summary>
    [JsonStringEnumMemberName("low-contrast")]
    LowContrast,

    /// <summary>The bottom of a text's letters is cut off (ios-run).</summary>
    [JsonStringEnumMemberName("sliced-text")]
    SlicedText,

    /// <summary>The first card of a list starts lower than the manifest allows, or there is none (ios-run).</summary>
    [JsonStringEnumMemberName("first-card")]
    FirstCard,

    /// <summary>The app isn't drawn at the pose's size (ios-run).</summary>
    [JsonStringEnumMemberName("screen-size")]
    ScreenSize,

    /// <summary>A control or text that no list scrolls is partly outside the screen (ios-run).</summary>
    [JsonStringEnumMemberName("cut-by-screen")]
    CutByScreen,

    /// <summary>A control or text lies under the time and the battery (ios-run).</summary>
    [JsonStringEnumMemberName("status-column")]
    StatusColumn,

    /// <summary>The keyboard isn't up, or it covers the box being typed in (ios-run).</summary>
    [JsonStringEnumMemberName("keyboard")]
    Keyboard,

    /// <summary>The app lost a draft or the chosen item when the phone was folded (ios-run).</summary>
    [JsonStringEnumMemberName("lost-on-fold")]
    LostOnFold,
}
