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

    /// <summary>What the editor calls a setting of a block.</summary>
    /// <param name="type">The step's type.</param>
    /// <param name="key">The setting's key.</param>
    /// <returns>The block field's caption, or null when no block has the type, the block has no such field or the field has no caption.</returns>
    internal string? Caption(string type, string key) =>
        catalog.Types.TryGetValue(type, out var block) ? block.Config.Fields.FirstOrDefault(f => string.Equals(f.Name, key, StringComparison.Ordinal))?.Caption : null;
}
