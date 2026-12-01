using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Core.Graph.Diff;

/// <summary>Turns a step's type and a setting's key into the words the editor shows.</summary>
/// <param name="catalog">The blocks.</param>
internal sealed class DiffKinds(IGraphBlockCatalog catalog)
{
    /// <summary>The step's kind in words: the block's title, or the type as written when no block has it.</summary>
    /// <param name="type">The step's type.</param>
    /// <returns>The words.</returns>
    internal string Of(string type) => catalog.Types.TryGetValue(type, out var block) ? block.Title : type;
}
