using Aw.Kernel;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What a sheet over the board works with.</summary>
/// <param name="Api">Sindri on the computer.</param>
/// <param name="Address">Where it answers now.</param>
/// <param name="Gate">The owner check, or null where there is none: a write that needs it is then refused.</param>
/// <param name="Explain">Turns a refusal into words.</param>
/// <param name="Reread">Reads the board again.</param>
/// <param name="Close">Takes the sheet off.</param>
internal sealed record BoardSheetPorts(ISindriApi Api, Func<Uri> Address, BiometricGate? Gate, Func<Error, string> Explain, Func<Task> Reread, Action Close);
