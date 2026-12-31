using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Views;
using CoreFoundation;

namespace Aw.Sindri.Ui.iOS.Host.Intents;

/// <summary>Process-lifetime reverse P/Invokes. Swift calls these on its own dispatch queue, never on the main thread.</summary>
internal static unsafe partial class IntentNativeBridge
{
    // Only the main queue creates ports (UIKit) or touches the scene. A headless launch needs neither a window nor Avalonia.
    private static PhoneIntentHost Host { get => field ??= new PhoneIntentHost(Composition.Ports()); }

    internal static PhoneApp CreateApp() => new(Host.Ports) { Intents = Host };

    internal static void Register() => RegisterCallbacks(&Invoke, &Free);

    [LibraryImport("__Internal", EntryPoint = "sindri_intents_register")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void RegisterCallbacks(delegate* unmanaged[Cdecl]<byte*, int, int*, byte*> invoke, delegate* unmanaged[Cdecl]<byte*, void> free);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte* Invoke(byte* input, int length, int* outputLength)
    {
        if (outputLength is null)
        {
            return null;
        }

        *outputLength = 0;
        if (input is null || length is <= 0 or > IntentBridgeMarshaling.MaxPayloadBytes)
        {
            return null;
        }

        try
        {
            var response = Dispatch(new ReadOnlySpan<byte>(input, length).ToArray());
            if (response is null)
            {
                return null;
            }

            var output = (byte*)NativeMemory.Alloc((nuint)response.Length);
            response.CopyTo(new Span<byte>(output, response.Length));
            *outputLength = response.Length;
            return output;
        }
#pragma warning disable CA1031 // why: a managed exception must never unwind across the C ABI, even during startup
        catch (Exception)
        {
            return null;
        }
#pragma warning restore CA1031
    }

    private static byte[]? Dispatch(byte[] input)
    {
        PhoneIntentHost? host = null;
        DispatchQueue.MainQueue.DispatchSync(() =>
        {
            if (UIApplication.SharedApplication.ProtectedDataAvailable)
            {
                host = Host;
            }
        });
        if (host is null)
        {
            return null;
        }

        // Only the dedicated native queue waits. The main thread stays free for the app lock and scene lifecycle.
#pragma warning disable RS0030 // why: the synchronous C ABI must return bytes before Swift resumes its checked continuation on this dedicated queue
        return host.DispatchAsync(input, DispatchQueue.MainQueue.DispatchAsync).GetAwaiter().GetResult();
#pragma warning restore RS0030
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Free(byte* output) => NativeMemory.Free(output);
}
