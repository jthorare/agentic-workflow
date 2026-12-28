using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The owner check in memory: it passes unless the test says otherwise, or waits for the test's answer.</summary>
internal sealed class FakeAppLock : IAppLock
{
    public bool IsAvailable { get; set; } = true;

    public string Name { get; set; } = "Face ID";

    internal bool Passes { get; set; } = true;

    internal TaskCompletionSource<bool>? Waits { get; set; }

    internal List<UnlockMethod> Asked { get; } = [];

    /// <summary>What each question said a yes is for.</summary>
    internal List<string> Reasons { get; } = [];

    public Task<bool> Unlock(UnlockMethod method, string reason, CancellationToken cancellationToken)
    {
        Asked.Add(method);
        Reasons.Add(reason);
        return Waits?.Task ?? Task.FromResult(Passes);
    }
}
