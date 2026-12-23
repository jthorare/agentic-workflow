namespace Aw.Sindri.Core.Tunnel;

/// <summary>The person's ssh config, read for suggestions only (tunnel design 1): ssh itself resolves whatever is picked or typed.</summary>
public interface ISshConfigSource
{
    /// <summary>The Host aliases of the config and the files it includes, without patterns, each once, in file order. Empty when there is no config.</summary>
    /// <returns>The aliases.</returns>
    public IReadOnlyList<string> Aliases();
}
