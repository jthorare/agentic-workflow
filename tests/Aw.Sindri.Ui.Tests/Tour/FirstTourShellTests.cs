using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Tour;

/// <summary>Shell, preferences, palette, and Settings wiring for the first-run tour (#6111).</summary>
[Lane(TestLane.Unit)]
public sealed class FirstTourShellTests
{
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> ConnectedShell(InMemoryEndpointRecords records, Preferences preferences, CancellationToken runToken)
    {
        var shell = new ShellViewModel(records, new FakeSindriApi(), _clock, preferences, new FakeClipboard());
        await shell.Restore(Token);
        var run = shell.Run(runToken);
        await ShellWait.Until(shell, run, () => shell.State == ShellState.Normal, Token);
        return shell;
    }

    [Fact]
    public void TourDone_defaults_to_false_and_round_trips_through_preferences_json()
    {
        Assert.False(UiPreferences.Defaults.TourDone);
        Assert.False(PreferencesJson.Read(Encoding.UTF8.GetBytes("{\"version\":1}")).TourDone);

        var kept = UiPreferences.Defaults with { TourDone = true };
        var read = PreferencesJson.Read(PreferencesJson.Write(kept));

        Assert.True(read.TourDone);
        Assert.Equal(kept, read);
    }

    [Fact]
    public async Task Completing_or_skipping_the_tour_persists_TourDone_and_prevents_auto_offer_after_restore()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var preferences = new Preferences(_store);
        var first = await ConnectedShell(records, preferences, stop.Token);

        Assert.True(first.OfferFirstTour());
        Assert.True(first.Tour.IsOpen);

        first.Tour.Close();
        await preferences.Flush();
        Assert.True((await preferences.Load(Token)).TourDone);

        var second = await ConnectedShell(records, new Preferences(_store), stop.Token);
        Assert.True(second.Tour.HasSeen);
        Assert.False(second.OfferFirstTour());
        Assert.False(second.Tour.IsOpen);

        await stop.CancelAsync();
    }

    [Fact]
    public async Task Command_palette_offers_Take_the_tour_and_opens_it()
    {
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);

        shell.Palette.Open();
        shell.Palette.Query = "tour";
        var entry = Assert.Single(shell.Palette.Entries, static e => string.Equals(e.Id, PaletteEntry.StartTourId, StringComparison.Ordinal));

        await shell.Palette.Run(entry, Token);

        Assert.False(shell.Palette.IsOpen);
        Assert.True(shell.Tour.IsOpen);
        Assert.Equal(0, shell.Tour.StepIndex);
    }

    [Fact]
    public async Task The_Mate_does_not_open_while_the_tour_is_open()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var shell = await ConnectedShell(records, new Preferences(_store), stop.Token);
        shell.OpenTour();

        var used = shell.PressMate();   // what the macOS menu item calls

        Assert.Equal((false, false, true), (used, shell.Mate.IsOpen, shell.Tour.IsOpen));
        await stop.CancelAsync();
    }

    [Fact]
    public void Settings_offers_Take_the_tour_and_matches_the_tour_filter()
    {
        var opened = 0;
        using var settings = new SettingsViewModel(new Preferences(_store), new FakeMotionPreference(), static _ => { }) { StartTour = () => opened++ };

        Assert.True(settings.HasTour);
        Assert.True(SettingsFilter.Matches(SettingsSection.ThisApp, "tour"));

        settings.StartFirstTour();

        Assert.Equal(1, opened);
    }
}
