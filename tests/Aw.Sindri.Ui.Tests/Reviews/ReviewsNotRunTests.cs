using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>A cancelled check on the review pages (#6883): neither a failure nor a pass, and named.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsNotRunTests
{
    [Fact]
    public void A_cancelled_required_check_did_not_run_and_offers_no_fix_task()
    {
        var row = new ReviewCheckRowViewModel(new ReviewCheckView("ui", "UI tests ran", "ci", "cancelled", "ui-tests: cancelled on a1b2c3d", FixTask: false));

        Assert.Equal(("didn't run", StateGlyph.Warning, false), (row.StatusWord, row.Glyph, row.CanSendFix));
    }

    [Theory]
    [InlineData("Bash tests", "Bash tests didn't run")]
    [InlineData(null, "A check didn't run")]
    [InlineData("Bash\u202e tests\u001b", "Bash tests didn't run")]
    public void The_words_name_the_check_without_control_or_direction_characters(string? served, string words) =>
        Assert.Equal(words, Labels.BoardCi("cancelled", served));
}
