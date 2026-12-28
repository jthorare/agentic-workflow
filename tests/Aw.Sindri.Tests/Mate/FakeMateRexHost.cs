using Aw.Kernel;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A Rex that places a block for the Mate it starts and drops it when stopped.</summary>
internal sealed class FakeMateRexHost : IMateRexHost
{
    private MateRexBlock? _current;

    public IReadOnlyDictionary<string, string>? LastEnv { get; private set; }

    public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult(_current);

    public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult<bool?>(_current is not null);

    public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken)
    {
        LastEnv = env;
        _current = new MateRexBlock("session:01a2951f-49fe-7887-b000-c1ea7b801a23", "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0");
        return ValueTask.FromResult(Results.Success<MateRexBlock?>(_current));
    }

    public ValueTask Stop(CancellationToken cancellationToken)
    {
        _current = null;
        return ValueTask.CompletedTask;
    }
}
