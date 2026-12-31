using Aw.Architecture.Tests.Fixtures.UiServer.Contracts;

namespace Aw.Architecture.Tests.Fixtures.Ui.ViewModels;

// ARCH-UI-001 green: a view model over the server's wire contract.
internal sealed class ContractViewModel
{
    public ServerStatusWire? Status { get; set; }
}
