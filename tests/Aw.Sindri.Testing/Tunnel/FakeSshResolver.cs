using Aw.Kernel;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Testing.Tunnel;

/// <summary>An 'ssh -G' that gives one answer for every host.</summary>
public sealed class FakeSshResolver : ISshResolver
{
    /// <summary>Gets or sets the answer.</summary>
    public Result<SshResolved> Answer { get; set; } = new SshResolved("10.0.0.5", "joi", 22);

    /// <summary>Gets the hosts it was asked for.</summary>
    public IList<string> Asked { get; } = [];

    /// <inheritdoc />
    public ValueTask<Result<SshResolved>> Resolve(SshHost host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        Asked.Add(host.Value);
        return ValueTask.FromResult(Answer);
    }
}
