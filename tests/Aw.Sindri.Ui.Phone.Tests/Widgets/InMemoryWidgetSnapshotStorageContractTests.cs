using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Tests.Widgets;

/// <summary>Binds <see cref="WidgetSnapshotStorageContract"/> to <see cref="InMemoryWidgetSnapshotStorage"/>.</summary>
[Trait("Lane", "unit")]
public sealed class InMemoryWidgetSnapshotStorageContractTests : WidgetSnapshotStorageContract
{
    protected override IWidgetSnapshotStorage CreateStorage() => new InMemoryWidgetSnapshotStorage();
}
