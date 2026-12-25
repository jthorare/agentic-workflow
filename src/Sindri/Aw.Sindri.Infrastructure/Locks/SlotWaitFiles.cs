using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Locks;

/// <summary><see cref="ISlotWaits"/> over the files 'heavy' writes in its locks folder.</summary>
/// <param name="locks">The locks folder.</param>
internal sealed class SlotWaitFiles(string locks) : ISlotWaits
{
    public TimeSpan Waited(string worktree, DateTimeOffset since, DateTimeOffset now) => throw new NotSupportedException(locks);
}
