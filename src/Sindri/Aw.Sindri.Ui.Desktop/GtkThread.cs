using System.Runtime.InteropServices;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>Runs work on GTK's thread, which Avalonia starts with the first web view. Work runs in the order it was given.</summary>
internal static partial class GtkThread
{
    private static readonly SourceFunc _once = Once;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SourceFunc(nint data);

    /// <summary>Runs <paramref name="work"/> on GTK's thread.</summary>
    /// <param name="work">The work.</param>
    /// <returns>A task that ends after it ran, on no particular thread.</returns>
    internal static Task Run(Action work)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = new Action(() =>
        {
            try
            {
                work();
                done.SetResult();
            }
#pragma warning disable CA1031 // an exception must not cross into GTK's loop: it goes to who waits for the work
            catch (Exception e)
#pragma warning restore CA1031
            {
                done.SetException(e);
            }
        });
        _ = TimeoutAdd(0, _once, GCHandle.ToIntPtr(GCHandle.Alloc(job)));
        return done.Task;
    }

    private static int Once(nint data)
    {
        var handle = GCHandle.FromIntPtr(data);
        var job = handle.Target as Action;
        handle.Free();
        job?.Invoke();
        return 0;   // not again
    }

    [LibraryImport("libglib-2.0.so.0", EntryPoint = "g_timeout_add")]
    private static partial uint TimeoutAdd(uint milliseconds, SourceFunc work, nint data);
}
