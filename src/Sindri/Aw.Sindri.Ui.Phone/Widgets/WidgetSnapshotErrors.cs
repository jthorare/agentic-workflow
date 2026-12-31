using Aw.Kernel;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>Stable catalogue error definitions for <see cref="WidgetSnapshot"/> encoding and storage.</summary>
internal static class WidgetSnapshotErrors
{
    /// <summary>AW-WIDGET-001: serialized snapshot payload is empty.</summary>
    internal static readonly ErrorDefinition Empty = new("AW-WIDGET-001", ErrorKind.Invalid, "Widget snapshot payload is empty.");

    /// <summary>AW-WIDGET-002: serialized snapshot exceeds the 64 KB cap.</summary>
    internal static readonly ErrorDefinition TooLarge = new(
        "AW-WIDGET-002",
        ErrorKind.Invalid,
        $"Widget snapshot exceeds the {WidgetSnapshot.MaxSnapshotBytes} byte limit.");

    /// <summary>AW-WIDGET-003: serialized snapshot JSON could not be decoded.</summary>
    internal static readonly ErrorDefinition Invalid = new("AW-WIDGET-003", ErrorKind.Invalid, "Widget snapshot payload is invalid.");

    /// <summary>AW-WIDGET-004: store has been disposed.</summary>
    internal static readonly ErrorDefinition Disposed = new("AW-WIDGET-004", ErrorKind.Unavailable, "Widget snapshot store is disposed.");

    /// <summary>Bundled decode errors for <see cref="BoundedJsonCodec"/>.</summary>
    internal static BoundedJsonErrors Bounded { get; } = new(Empty, TooLarge, Invalid);
}
