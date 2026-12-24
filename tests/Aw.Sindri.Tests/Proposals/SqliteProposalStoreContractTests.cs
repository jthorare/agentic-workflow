using Aw.Kernel.Testing;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Evolve;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Proposals;

/// <summary>The release and conditional-stage contract against the ledger file.</summary>
[Lane(TestLane.Integration)]
public sealed class SqliteProposalStoreContractTests : ProposalStoreContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly LedgerDatabase _database;

    public SqliteProposalStoreContractTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), _clock);
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    protected override IProposalStore Create() => new SqliteProposalStore(_database, new SequentialIdGenerator(), _clock);

    protected override void Advance(TimeSpan by) => _clock.Advance(by);
}
