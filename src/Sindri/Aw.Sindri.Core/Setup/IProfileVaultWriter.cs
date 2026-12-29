using Aw.Kernel;

namespace Aw.Sindri.Core.Setup;

/// <summary>Edits the list 'context.sources.library.vaults' of the live profile in place. Nothing is written here: <see cref="IProfileKeyWriter.Save"/> saves a plan.</summary>
public interface IProfileVaultWriter
{
    /// <summary>Plans adding a vault at the end of the list, creating the list and its parents when missing.</summary>
    /// <param name="name">The vault's name.</param>
    /// <param name="path">Its folder, as typed.</param>
    /// <param name="deny">The globs it doesn't read; empty writes no key.</param>
    /// <returns>The file and the edited text; SND-PROFILE-002 for a layout Sindri won't edit; SND-PROFILE-004 when the file can't be read.</returns>
    public Result<ProfileKeyEdit> PlanAddVault(string name, string path, IReadOnlyList<string> deny);

    /// <summary>Plans removing the vault of that name; the text is unchanged when there is none.</summary>
    /// <param name="name">The vault's name.</param>
    /// <returns>As <see cref="PlanAddVault"/>.</returns>
    public Result<ProfileKeyEdit> PlanRemoveVault(string name);
}
