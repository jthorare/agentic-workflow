using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>An ssh config that names fixed aliases.</summary>
public sealed class FakeSshConfig(params string[] aliases) : ISshConfigSource
{
    /// <inheritdoc />
    public IReadOnlyList<string> Aliases() => aliases;
}
