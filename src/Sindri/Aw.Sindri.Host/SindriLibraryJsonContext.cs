using System.Text.Json.Serialization;
using Aw.Sindri.Features.LibraryRoots;

namespace Aw.Sindri.Host;

/// <summary>The JSON types of the design-doc library's folders (the linux team). A new one of this area goes here (issue 5664); SindriJson lists the context.</summary>
[JsonSerializable(typeof(AddLibraryRootRequest)), JsonSerializable(typeof(SetLibraryAwRequest)), JsonSerializable(typeof(LibraryRootResponse))]
internal sealed partial class SindriLibraryJsonContext : JsonSerializerContext;
