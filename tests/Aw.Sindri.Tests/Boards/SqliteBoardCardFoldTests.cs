using Aw.Kernel.Testing;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The card fold over SQLite: views.db with migration 0019.</summary>
[Lane(TestLane.Integration)]
public sealed class SqliteBoardCardFoldTests : BoardCardFoldContract, IDisposable
{
    private readonly TempHome _home = new();
    private SqliteViews? _views;

    public void Dispose()
    {
        _views?.Dispose();
        _home.Dispose();
    }

    protected override (IViewStore Store, IViewReader Reader) Create()
    {
        _views = new SqliteViews(_home.Path);
        return (_views.Store, _views.Reader);
    }
}
