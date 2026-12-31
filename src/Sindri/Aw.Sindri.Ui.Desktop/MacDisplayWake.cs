using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Pre-flight display wake for macOS (issue #7465): Avalonia.Native creates a CVDisplayLink during platform
/// initialization and throws (-6661, kCVReturnInvalidArgument) when no display is active, leaving a static
/// ComPtr&lt;IAvnDispatcher&gt; that aborts (SIGABRT, 134) at process exit. When no display is active, this declares
/// local user activity via IOKit so macOS wakes the display and waits briefly for CVDisplayLink to succeed before
/// Avalonia initializes; if no display becomes active, it fails cleanly inside SingleLaunch's SND-UI-004 boundary
/// without ever loading Avalonia.Native.
/// </summary>
internal static partial class MacDisplayWake
{
    /// <summary>CoreVideo's kCVReturnSuccess.</summary>
    internal const int CvReturnSuccess = 0;

    /// <summary>How long to wait for a sleeping display to wake before giving up.</summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How often to re-probe CoreVideo while the display is waking.</summary>
    internal static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const uint Utf8Encoding = 0x08000100u;
    private const uint UserActiveLocal = 0u;
    private const string AssertionName = "Sindri UI launch";

    /// <summary>
    /// Ensures macOS has an active display for CoreVideo before Avalonia initializes. Returns <see langword="null"/>
    /// when a display is already active; otherwise returns the IOKit user-activity assertion to release once Avalonia's
    /// platform services finish starting.
    /// </summary>
    /// <param name="clock">The clock measuring the wake wait.</param>
    /// <returns>A power assertion to dispose after platform setup, or <see langword="null"/> if none was needed.</returns>
    [SupportedOSPlatform("macos")]
    internal static IDisposable? EnsureActiveDisplay(TimeProvider clock) =>
        EnsureActiveDisplay(ProbeDisplayLink, DeclareUserActivity, clock, Sleep);

    /// <summary>Test-drivable core of <see cref="EnsureActiveDisplay(TimeProvider)"/> using <see cref="DefaultTimeout"/>.</summary>
    /// <param name="probeDisplayLink">Returns 0 (kCVReturnSuccess) when an active display link can be created, else the CoreVideo error code.</param>
    /// <param name="declareUserActivity">Requests a display wake and returns the assertion handle, or <see langword="null"/> if the wake request failed.</param>
    /// <param name="clock">The clock measuring the wait against <see cref="DefaultTimeout"/>.</param>
    /// <param name="wait">Waits one poll step.</param>
    /// <returns>The wake assertion to dispose after platform setup, or <see langword="null"/> if the display was already active.</returns>
    internal static IDisposable? EnsureActiveDisplay(
        Func<int> probeDisplayLink,
        Func<IDisposable?> declareUserActivity,
        TimeProvider clock,
        Action<TimeSpan> wait) =>
        EnsureActiveDisplay(probeDisplayLink, declareUserActivity, clock, wait, DefaultTimeout);

    /// <summary>Test-drivable core of <see cref="EnsureActiveDisplay(TimeProvider)"/>.</summary>
    /// <param name="probeDisplayLink">Returns 0 (kCVReturnSuccess) when an active display link can be created, else the CoreVideo error code.</param>
    /// <param name="declareUserActivity">Requests a display wake and returns the assertion handle, or <see langword="null"/> if the wake request failed.</param>
    /// <param name="clock">The clock measuring the wait against <paramref name="timeout"/>.</param>
    /// <param name="wait">Waits one poll step.</param>
    /// <param name="timeout">Maximum time to wait for a display to wake.</param>
    /// <returns>The wake assertion to dispose after platform setup, or <see langword="null"/> if the display was already active.</returns>
    internal static IDisposable? EnsureActiveDisplay(
        Func<int> probeDisplayLink,
        Func<IDisposable?> declareUserActivity,
        TimeProvider clock,
        Action<TimeSpan> wait,
        TimeSpan timeout)
    {
        if (probeDisplayLink() == CvReturnSuccess)
        {
            return null;
        }

        var assertion = declareUserActivity();
        try
        {
            var code = WaitForActiveDisplay(probeDisplayLink, assertion is not null, clock, wait, timeout);
            if (code == CvReturnSuccess)
            {
                return assertion;
            }

            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"macOS display is unavailable (CVDisplayLink error {code})."));
        }
        catch
        {
            assertion?.Dispose();
            throw;
        }
    }

    /// <summary>Probes CVDisplayLinkCreateWithActiveCGDisplays and immediately releases any created link.</summary>
    /// <returns>0 on success, or the CoreVideo CVReturn error code (e.g. -6661 when displays are asleep).</returns>
    [SupportedOSPlatform("macos")]
    internal static int ProbeDisplayLink()
    {
        var code = Native.CVDisplayLinkCreateWithActiveCGDisplays(out var link);
        if (code == CvReturnSuccess && link != 0)
        {
            Native.CVDisplayLinkRelease(link);
        }

        return code;
    }

    /// <summary>Declares local user activity via IOPMAssertionDeclareUserActivity to wake a sleeping display.</summary>
    /// <returns>An assertion handle that calls IOPMAssertionRelease on dispose, or <see langword="null"/> if IOKit failed.</returns>
    [SupportedOSPlatform("macos")]
    internal static IDisposable? DeclareUserActivity()
    {
        var name = Native.CFStringCreateWithCString(0, AssertionName, Utf8Encoding);
        if (name == 0)
        {
            return null;
        }

        try
        {
            var result = Native.IOPMAssertionDeclareUserActivity(name, UserActiveLocal, out var id);
            return result == 0 && id != 0 ? new PowerAssertion(id) : null;
        }
        finally
        {
            Native.CFRelease(name);
        }
    }

    private static int WaitForActiveDisplay(
        Func<int> probeDisplayLink,
        bool canWait,
        TimeProvider clock,
        Action<TimeSpan> wait,
        TimeSpan timeout)
    {
        var started = clock.GetTimestamp();
        var code = probeDisplayLink();
        if (code == CvReturnSuccess || !canWait)
        {
            return code;
        }

        while (true)
        {
            var remaining = timeout - clock.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                return code;
            }

            wait(remaining < PollInterval ? remaining : PollInterval);
            code = probeDisplayLink();
            if (code == CvReturnSuccess)
            {
                return code;
            }
        }
    }

#pragma warning disable RS0030 // synchronous pre-flight on the main thread before Avalonia starts: waits out macOS display wake
    private static void Sleep(TimeSpan delay) => Thread.Sleep(delay);
#pragma warning restore RS0030

    [SupportedOSPlatform("macos")]
    private sealed class PowerAssertion(uint id) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                _ = Native.IOPMAssertionRelease(id);
            }
        }
    }

    [SupportedOSPlatform("macos")]
    private static partial class Native
    {
        [LibraryImport(CoreVideo, EntryPoint = "CVDisplayLinkCreateWithActiveCGDisplays")]
        internal static partial int CVDisplayLinkCreateWithActiveCGDisplays(out nint displayLink);

        [LibraryImport(CoreVideo, EntryPoint = "CVDisplayLinkRelease")]
        internal static partial void CVDisplayLinkRelease(nint displayLink);

        [LibraryImport(CoreFoundation, EntryPoint = "CFStringCreateWithCString", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

        [LibraryImport(CoreFoundation, EntryPoint = "CFRelease")]
        internal static partial void CFRelease(nint value);

        [LibraryImport(IOKit, EntryPoint = "IOPMAssertionDeclareUserActivity")]
        internal static partial int IOPMAssertionDeclareUserActivity(nint assertionName, uint userType, out uint assertionId);

        [LibraryImport(IOKit, EntryPoint = "IOPMAssertionRelease")]
        internal static partial int IOPMAssertionRelease(uint assertionId);
    }
}
