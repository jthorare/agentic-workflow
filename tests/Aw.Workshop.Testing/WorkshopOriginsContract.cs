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
        Assert.Null(result.Commit);
        Assert.False(string.IsNullOrWhiteSpace(result.Doubt));
    }
}
