using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>One code file as it stands at the diff's head: its text, its parsed symbols and their refs, named the way the build names them.</summary>
/// <param name="Path">The repo-relative path.</param>
/// <param name="Text">The file's text.</param>
/// <param name="Symbols">The parsed symbols in source order.</param>
/// <param name="Refs">One ref per symbol, null where the name makes none.</param>
internal sealed record HeadFile(string Path, string Text, IReadOnlyList<ParsedSymbol> Symbols, IReadOnlyList<SymbolRef?> Refs)
{
    /// <summary>The head's symbol with a ref, or null when the head no longer has it (moved, renamed or deleted).</summary>
    /// <param name="symbol">The ref.</param>
    /// <returns>The symbol.</returns>
    internal ParsedSymbol? Find(SymbolRef symbol)
    {
        for (var i = 0; i < Refs.Count; i++)
        {
            if (Refs[i] == symbol)
            {
                return Symbols[i];
            }
        }

        return null;
    }
}
