using System.Text.Json.Serialization;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Writes the 'field' extension of a library refusal.</summary>
[JsonSerializable(typeof(string))]
internal sealed partial class LibraryFieldJson : JsonSerializerContext;
