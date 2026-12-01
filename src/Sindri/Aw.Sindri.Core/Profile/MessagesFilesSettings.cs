using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>'messages.files' (messages spec §8.1, Release 3): the file cache.</summary>
/// <param name="CacheMb">Megabytes; default 500.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesFilesSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CacheMb = null);
