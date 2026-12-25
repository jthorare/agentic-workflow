using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>Names that say which row (review run 1, K10 / a11y-5, a11y-10; UI spec §11.2, §11.3): urgency word, chip, title, id, "new"; a control is its label and the row's id.</summary>
[Lane(TestLane.Unit)]
public sealed class NeedsYouNamesTests
{
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private NeedsYouRowViewModel Row(NeedsYouEntry entry, bool seen = true, bool reduced = false) => new(entry, seen, reduced, arrived: false, _clock);

    [Fact]
    public void A_row_name_is_urgency_chip_title_id_and_new_when_unseen()
    {
        Assert.Equal("needs you now, PARKED, Retry storm in outbox dispatcher, ITM-01JC8, new", Row(NeedsYouRows.Park(), seen: false).AccessibleName);
        Assert.Equal("needs you now, PARKED, Retry storm in outbox dispatcher, ITM-01JC8", Row(NeedsYouRows.Park(), seen: true).AccessibleName);
        Assert.Equal("failed, FAILED, Nightly index build, failure:service:index", Row(NeedsYouRows.Failure()).AccessibleName);
        Assert.Equal("to look at, PROFILE, Profile changed since approval · 2 keys, profile:drift", Row(NeedsYouRows.Profile()).AccessibleName);
    }

    [Fact]
    public void A_controls_name_and_title_button_use_the_rows_title_not_its_raw_id()
    {
        var park = Row(NeedsYouRows.Park());

        Assert.Equal("Grant rounds: Retry storm in outbox dispatcher", park.Controls[0].Name);
        Assert.Equal("Open Retry storm in outbox dispatcher", park.OpenName);
    }

    [Fact]
    public void Decision_row_controls_and_open_button_name_the_title_not_the_decision_id()
    {
        var decision = Row(NeedsYouRows.Decision() with { Title = "Which retry budget should sync use?" });

        Assert.Equal(["Accept: Which retry budget should sync use?", "Decline: Which retry budget should sync use?"], decision.Controls.Select(c => c.Name), StringComparer.Ordinal);
        Assert.Equal("Open Which retry budget should sync use?", decision.OpenName);
    }

    [Fact]
    public void An_untitled_row_falls_back_to_its_id_for_control_and_open_names()
    {
        var untitled = Row(NeedsYouRows.Park() with { Title = string.Empty });

        Assert.Equal("Grant rounds: ITM-01JC8", untitled.Controls[0].Name);
        Assert.Equal("Open ITM-01JC8", untitled.OpenName);
    }

    [Fact]
    public void A_decision_options_name_is_its_label_and_the_decisions_id()
    {
        var sheet = new DecisionSheetViewModel(new FakeSindriApi(), () => null, _clock, new DecisionSender(new FakeSindriApi()));
        sheet.Show(Row(NeedsYouRows.Decision()));

        Assert.Equal(["Accept DEC-1", "Decline DEC-1"], sheet.Options.Select(o => o.Name), StringComparer.Ordinal);
    }

}
