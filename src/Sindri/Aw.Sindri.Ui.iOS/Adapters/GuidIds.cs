using Aw.Kernel.Ids;

namespace Aw.Sindri.Ui.iOS.Adapters;

/// <summary>Random ids.</summary>
internal sealed class GuidIds : IIdGenerator
{
    /// <inheritdoc />
    public Guid NewId() => Guid.NewGuid();
}
