using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>One book and runner across headless launch and scene creation. Only the UI thread owns pending navigation.</summary>
internal sealed partial class PhoneIntentHost : IDisposable
{
    private readonly PhoneIntentRunner _runner;
    private readonly PhoneIntentDispatcher _dispatcher;
    private volatile PhoneViewModel? _phone;
    private IntentResponse? _pending;

    internal PhoneIntentHost(PhonePorts ports, WidgetPorts? widgets = null)
    {
        Ports = ports;
        Book = new PhoneBook(ports.Store);
        _runner = new PhoneIntentRunner(ports, Book, () => _phone?.Session);
        var boards = new BoardCache();
        Book.Snapshots.Wiped = boards.Invalidate;   // the names that Siri knows are read from the computer too
        _dispatcher = new PhoneIntentDispatcher(_runner, Book, boards, new IntentSpokenFormatter(), ports.Clock);
        Widgets = widgets is null ? null : new WidgetSnapshotBuilder(widgets, Book, ReadForWidgets, ports.Clock);
    }

    internal PhonePorts Ports { get; }

    internal PhoneBook Book { get; }

    internal void Attach(PhoneViewModel phone)
    {
        _phone = phone;
        if (_pending is { } target)
        {
            _pending = null;
            phone.OpenIntent(Target(target));
        }

        OpenKeptDoor(phone);
    }

    internal Task<byte[]> DispatchAsync(byte[] input, Action<Action> post) =>
        IntentBridgeMarshaling.InvokeAsync(input, async (request, token) =>
        {
            var response = await _dispatcher.DispatchAsync(request, token).ConfigureAwait(false);
            // Other writes request a foreground continuation first. Swift sends OpenSindri only on consent.
            if (response.RequiresForeground && (request.Intent == "StartAgent" || request.Intent == "OpenSindri"))
            {
                post(() => Navigate(response));
            }

            return response;
        });

    public void Dispose()
    {
        Widgets?.Dispose();
        _runner.Dispose();
    }

    private void Navigate(IntentResponse response)
    {
        if (_phone is { } phone)
        {
            phone.OpenIntent(Target(response));
        }
        else
        {
            _pending = response;
        }
    }

    private static IntentTarget Target(IntentResponse response) =>
        new(response.ComputerId, response.ForegroundReason, response.TargetTab, response.TargetId);
}
