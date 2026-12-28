using Aw.Kernel;

namespace Aw.Sindri.Core.Setup;

/// <summary>Adds one entry to a list of the live profile file in place; every other line, its comments and the order stay. <see cref="IProfileKeyWriter.Save"/> writes the plan.</summary>
public interface IProfileListWriter
{
    /// <summary>Plans adding <paramref name="item"/> at the end of the list <paramref name="keyPath"/> and writes nothing; a missing list, and its missing parents, are created.</summary>
    /// <param name="keyPath">The dotted key, such as `context.sources.github.repos`.</param>
    /// <param name="item">The entry, one line of text.</param>
    /// <returns>The file, the edited text and whether it differs; SND-CLI-003 for a bad key or entry; SND-PROFILE-002 for a layout Sindri won't edit; SND-PROFILE-004 when the file can't be read.</returns>
    public Result<ProfileKeyEdit> PlanAdd(string keyPath, string item);
}
