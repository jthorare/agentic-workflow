using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>Source-generated JSON context for <see cref="WidgetSnapshot"/>; used only through <see cref="Kernel.Json.AwJson"/>.</summary>
[JsonSerializable(typeof(WidgetSnapshot))]
[JsonSerializable(typeof(WidgetComputerSummary))]
[JsonSerializable(typeof(WidgetItemSummary))]
[JsonSerializable(typeof(WidgetDoor))]
internal sealed partial class WidgetSnapshotJsonContext : JsonSerializerContext;
