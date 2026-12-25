using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>Setup's own words name only what exists (#3115): no approval step, no fixed count of steps, and the model picker by that name.</summary>
[Lane(TestLane.Unit)]
public sealed class SetupWordsTests
{
    [Fact]
    public void The_line_under_the_lead_counts_no_steps() =>
        Assert.Equal("Sindri does most of the steps for you; you decide the ones that give it access.", Labels.SetupSubline);

    [Fact]
    public void Adding_a_repo_says_it_saves_the_settings() =>
        Assert.Equal("Choose the top folder of a git checkout. Adding it saves your settings.", Labels.SetupRepoBody);

    [Fact]
    public void A_repo_the_profile_does_not_name_is_asked_for_without_an_approval() => Assert.Equal("Add the repository first.", Labels.SetupErr004);

    [Fact]
    public void A_done_settings_step_says_they_are_saved() =>
        Assert.Equal("Your settings are saved.", Labels.SetupSubFor("profile", "done", waiting: false, "served", detail: null));

    [Fact]
    public void A_settings_step_that_needs_the_person_says_what_sindri_served() =>
        Assert.Equal("served", Labels.SetupSubFor("profile", "needs-you", waiting: false, "served", detail: null));

    [Fact]
    public void A_picked_model_is_named_as_the_pickers() => Assert.Equal("Model: Haiku, picked by the model picker", Labels.ModelCellName("Haiku", "jev"));

    [Fact]
    public void The_why_panel_names_the_model_picker() =>
        Assert.Equal(("asking the model picker", "Models the picker was shown", "Files the picker saw"), (Labels.AskingJev, Labels.WhyCandidates, Labels.WhyFiles));
}
