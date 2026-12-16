using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>A symbol the diff adds or mostly rewrites: the duplicate check's subject.</summary>
/// <param name="File">Its file at the head.</param>
/// <param name="Symbol">The parsed symbol.</param>
/// <param name="Ref">Its ref, the one the build would give it.</param>
internal sealed record FreshSymbol(HeadFile File, ParsedSymbol Symbol, SymbolRef Ref);
