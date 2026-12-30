using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>Stands for the runner of issue 7047: "starts" an app at the address a test gives its commit, and remembers what was started and stopped.</summary>
internal sealed class FakeProofApps : IProofApps
{
    private readonly Dictionary<string, Uri> _addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Error> _errors = new(StringComparer.Ordinal);

    /// <summary>'start' and 'stop' with the commit, in order.</summary>
    public List<string> Calls { get; } = [];

    public bool Ready { get; set; } = true;

    public FakeProofApps At(string commit, Uri address)
    {
        _addresses[commit] = address;
        return this;
    }

    public FakeProofApps Fails(string commit, ErrorDefinition error, string why)
    {
        _errors[commit] = error.With(why);
        return this;
    }

    public ValueTask<Result<IProofApp>> Start(string repoPath, string commit, CancellationToken cancellationToken)
    {
        Calls.Add("start " + commit[..1]);
        return ValueTask.FromResult(_errors.TryGetValue(commit, out var error) ? error
            : _addresses.TryGetValue(commit, out var address) ? new App(address, () => Ready, () => Calls.Add("stop " + commit[..1]))
            : (Result<IProofApp>)SindriErrors.ProofAppFailed.With("no app of that commit"));
    }

    private sealed class App(Uri address, Func<bool> ready, Action stop) : IProofApp
    {
        public bool IsReady => ready();

        public Uri Address { get; } = address;

        public ValueTask DisposeAsync()
        {
            stop();
            return ValueTask.CompletedTask;
        }
    }
}
