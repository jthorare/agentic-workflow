using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Profile;

/// <summary>Adding one entry to a list of the profile (continued): a block list or a flow list on one line; a missing list is created as one.</summary>
internal static partial class ProfileKeyText
{
    /// <summary>Adds <paramref name="item"/> at the end of the list <paramref name="keyPath"/> in <paramref name="text"/>.</summary>
    /// <param name="text">The profile file's text.</param>
    /// <param name="keyPath">The dotted key.</param>
    /// <param name="item">The entry.</param>
    /// <returns>The edited text; SND-CLI-003 for a bad key or an entry over several lines; SND-PROFILE-002 for a layout it won't edit.</returns>
    internal static Result<string> Add(string text, string keyPath, string item) => throw new NotSupportedException();
}
