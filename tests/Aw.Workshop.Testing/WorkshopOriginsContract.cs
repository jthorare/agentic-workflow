using Aw.Kernel.Testing;
using Aw.Workshop.Core;
using Xunit;

namespace Aw.Workshop.Testing;

/// <summary>An unknown checkout can never supply a trusted commit for an approval.</summary>
public abstract class WorkshopOriginsContract
{
    protected abstract IWorkshopOrigins Create();

    [Fact]
    public async Task Unknown_checkout_has_no_commit_and_explains_the_doubt()
    {
        var missing = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var result = await Create().Of(new WorkshopTarget("sample", missing, missing), TestContext.Current.CancellationToken);
        if (result.Commit is not null || string.IsNullOrWhiteSpace(result.Doubt))
        {
            throw new ContractViolationException("An unknown checkout must return a reason and no trusted commit.");
        }
    }
}
