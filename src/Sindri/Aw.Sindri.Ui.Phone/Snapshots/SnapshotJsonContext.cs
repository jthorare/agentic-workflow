using System.Text.Json.Serialization;

namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>The JSON of the snapshots. A file of another shape, as an older app wrote it, doesn't read and counts as none.</summary>
[JsonSerializable(typeof(BoardsSnapshot))]
[JsonSerializable(typeof(NeedsYouSnapshot))]
[JsonSerializable(typeof(UsageSnapshot))]
internal sealed partial class SnapshotJsonContext : JsonSerializerContext;
