using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ConnectAccount;

/// <summary>Disconnect one account of the accounts question (`DELETE /sindri/setup/accounts/{provider}`, first-run spec §4.2). A person or an agent session may run it.</summary>
/// <param name="Provider">github (linear and slack come with their sign-ins).</param>
internal sealed record DisconnectAccountRequest(string Provider) : ICommand<ConnectAccountResponse>;
