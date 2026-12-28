namespace Aw.CodeIndex.Tests.Build;

/// <summary>Cancels a build when it reports a given progress line, as a stop of the control plane does in the middle of one.</summary>
internal sealed class StopAt(string line, CancellationTokenSource stop) : IProgress<string>
{
    public void Report(string value)
    {
        if (string.Equals(value, line, StringComparison.Ordinal))
        {
            stop.Cancel();
        }
    }
}
