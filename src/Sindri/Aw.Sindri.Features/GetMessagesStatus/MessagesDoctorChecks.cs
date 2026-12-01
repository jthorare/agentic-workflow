using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.GetMessagesStatus;

#pragma warning disable MA0182 // registered by the green commit
/// <summary>A stub until its M1f commit (messages spec §8.4, §14): the four 'messages:*' doctor rows.</summary>
/// <param name="connections">Reads the 'slack:messages' connection.</param>
/// <param name="store">Reads messages.db.</param>
/// <param name="ledger">Reads the last poll.</param>
/// <param name="environment">Reads the process environment.</param>
internal sealed class MessagesDoctorChecks(IConnectionStore connections, IMessagesStore store, ILedgerReader ledger, IEnvironmentReader environment) : IDoctorChecks
{
    internal const string Token = "messages:token";
    internal const string Sync = "messages:sync";
    internal const string Store = "messages:store";
    internal const string Model = "messages:model";

    public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        _ = (connections, store, ledger, environment);
        throw new NotSupportedException("MessagesDoctorChecks is not built yet: messages spec §14 phase M1f");
    }
}
#pragma warning restore MA0182
