using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>The keys of a computer that links through its ssh program: ssh signs in with the person's own, so the link holds none.</summary>
internal sealed class ProgramKeys : ILinkKeys
{
    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken) => ValueTask.FromResult<IKeySigner>(NoKey.Instance);
}
