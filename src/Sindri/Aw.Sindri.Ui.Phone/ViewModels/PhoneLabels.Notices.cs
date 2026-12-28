namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The words about notifications.</summary>
internal static partial class PhoneLabels
{
    /// <summary>Where one computer stands.</summary>
    internal static string NoticeLine(bool on, bool held, NoticeFault? fault) => fault switch
    {
        NoticeFault.NoAddress => "Apple gave this phone no address. Check the network.",
        NoticeFault.Outdated => "Its Sindri is too old for notifications. Update Sindri on it.",
        NoticeFault.Failed => on ? "It didn't get the address. Tried again at the next connect." : "It didn't answer. Turned off at the next connect.",
        _ => (on, held) switch
        {
            (true, true) => "On",
            (true, false) => "Turned on at the next connect",
            (false, true) => "Turned off at the next connect",
            (false, false) => "Off",
        },
    };
}
