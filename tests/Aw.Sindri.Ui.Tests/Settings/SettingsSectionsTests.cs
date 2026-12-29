using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' list of sections: one section at a time, and the search finds across all of them and names them.</summary>
[Lane(TestLane.Unit)]
public sealed class SettingsSectionsTests
{
    private SettingsViewModel Settings() => new(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), static _ => { });

    [Fact]
    public void A_page_with_no_setup_lists_and_opens_This_app()
    {
        using var settings = Settings();

        Assert.Equal([SettingsSection.ThisApp], settings.SectionList.Select(static e => e.Section));
        Assert.Equal(SettingsSection.ThisApp, settings.SelectedEntry?.Section);
        Assert.Equal(Labels.ThisApp, settings.SelectedEntry?.Name);
    }

    [Fact]
    public void An_unchanged_list_is_the_same_instance_so_the_list_box_keeps_its_focus()
    {
        using var settings = Settings();
        var before = settings.SectionList;

        settings.Filter = "motion";

        Assert.Same(before, settings.SectionList);
    }

    [Fact]
    public void A_search_names_the_sections_it_found()
    {
        using var settings = Settings();

        settings.Filter = "motion";

        Assert.Equal(Labels.SettingsFoundIn(Labels.ThisApp), settings.FoundInText);
        Assert.True(settings.HasFoundIn);
    }

    [Fact]
    public void A_search_with_no_match_lists_nothing()
    {
        using var settings = Settings();

        settings.Filter = "zzzz";

        Assert.Empty(settings.SectionList);
        Assert.False(settings.HasFoundIn);
        Assert.True(settings.HasNoMatch);
    }

    [Fact]
    public void Opening_a_section_clears_the_search()
    {
        using var settings = Settings();
        settings.Filter = "motion";

        settings.Open(SettingsSection.ThisApp);

        Assert.Equal(string.Empty, settings.Filter);
    }

    [Fact]
    public void A_list_box_that_loses_its_selection_changes_nothing()
    {
        using var settings = Settings();

        settings.SelectedEntry = null;

        Assert.Equal(SettingsSection.ThisApp, settings.SelectedEntry?.Section);
    }

    [Theory]
    [InlineData("Setup")]
    [InlineData("Choices")]
    [InlineData("Sandbox")]
    [InlineData("Library")]
    [InlineData("Connections")]
    [InlineData("RemoteAccess")]
    [InlineData("ThisApp")]
    public void A_sections_own_name_finds_it(string section)
    {
        var parsed = Enum.Parse<SettingsSection>(section);

        Assert.True(SettingsFilter.Matches(parsed, Labels.SettingsSectionName(parsed)));
    }
}
