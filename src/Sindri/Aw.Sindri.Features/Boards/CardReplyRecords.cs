using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>The records a reply writes.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record CardReplyRecords(ICardReplyStore Store, ILedgerReader Ledger, HeldLease Held);
