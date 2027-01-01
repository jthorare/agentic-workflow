namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Reference-counted disposal gate that defers resource cleanup until all in-flight operations and any dispose hook complete.</summary>
internal sealed class DeferredDisposeGate
{
    private readonly Lock _lock = new();
    private int _active;
    private bool _disposed;

    /// <summary>Attempts to enter an active operation; returns false once disposal has started.</summary>
    internal bool TryEnter()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return false;
            }

            _active++;
            return true;
        }
    }

    /// <summary>Exits an active operation and runs <paramref name="cleanup"/> if disposal was requested and no references remain.</summary>
    internal void Exit(Action cleanup)
    {
        bool cleanupNow;
        lock (_lock)
        {
            _active--;
            cleanupNow = _disposed && _active == 0;
        }

        if (cleanupNow)
        {
            cleanup();
        }
    }

    /// <summary>Marks the gate disposed, optionally runs <paramref name="onDisposing"/> while holding a reference, and runs <paramref name="cleanup"/> once idle.</summary>
    internal void Dispose(Action cleanup, Action? onDisposing = null)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _active++;
        }

        try
        {
            onDisposing?.Invoke();
        }
        finally
        {
            Exit(cleanup);
        }
    }
}
