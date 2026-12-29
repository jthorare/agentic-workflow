using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A change keeps the rows that stay: the saved computers, the Notifications page and the times of the Lock page.</summary>
[Trait("Lane", "unit")]
public sealed class KeptRowsFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));

    [Fact]
    public void An_edit_keeps_the_row_and_its_tap_uses_the_new_address() => _rig.Run(async () =>
    {
        var list = _rig.On<ComputersViewModel>();
        var (studio, work) = (list.Rows[0], list.Rows[1]);
        await list.ToggleEdit.Run();
        await studio.Open.Run();
        var form = _rig.On<ComputerFormViewModel>();
        form.Host = "10.0.0.12";
        await form.Submit.Run();

        Assert.Same(studio, list.Rows[0]);
        Assert.Same(work, list.Rows[1]);
        Assert.StartsWith("joi@10.0.0.12 ", studio.Line, StringComparison.Ordinal);

        await studio.Open.Run();

        Assert.Equal("10.0.0.12", _rig.On<ComputerFormViewModel>().Host);
    });

    [Fact]
    public void A_computer_that_goes_keeps_the_other_row_and_its_tap() => _rig.Run(async () =>
    {
        var list = _rig.On<ComputersViewModel>();
        var work = list.Rows[1];
        await list.ToggleEdit.Run();
        await list.Rows[0].Open.Run();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        var remove = _rig.On<RemoveComputerViewModel>();
        remove.AlsoKey = false;
        await remove.Remove.Run();

        Assert.Same(work, Assert.Single(list.Rows));

        await work.Open.Run();

        Assert.Equal(PhoneRig.Work.Host, _rig.On<ComputerFormViewModel>().Host);
    });

    [Fact]
    public void A_computer_that_comes_or_goes_keeps_the_other_notification_rows()
    {
        var page = new NoticesViewModel(static () => Task.CompletedTask, static () => { }, static () => { });
        page.Show(refused: false, [Row("studio", on: false)]);
        var studio = page.Rows[0];

        page.Show(refused: false, [Row("work", on: false), Row("studio", on: true)]);

        Assert.Equal(["work", "studio"], page.Rows.Select(static r => r.Name), StringComparer.Ordinal);
        Assert.Same(studio, page.Rows[1]);
        Assert.Equal([false, true], page.Rows.Select(static r => r.IsOn));
        var work = page.Rows[0];

        page.Show(refused: false, [Row("work", on: true)]);

        Assert.Same(work, Assert.Single(page.Rows));
        Assert.True(work.IsOn);
    }

    [Fact]
    public void A_pick_of_a_lock_time_keeps_the_choices_and_moves_the_mark() => _rig.Run(async () =>
    {
        await _rig.On<ComputersViewModel>().OpenLock.Run();
        var settings = _rig.On<LockSettingsViewModel>();
        var choices = settings.Choices.ToList();

        await choices[1].Choose.Run();

        Assert.Equal(choices.Count, settings.Choices.Count);
        Assert.All(choices.Zip(settings.Choices), static pair => Assert.Same(pair.First, pair.Second));
        Assert.Equal([false, true, false, false], settings.Choices.Select(static c => c.IsOn));

        await choices[0].Choose.Run();

        Assert.Equal([true, false, false, false], settings.Choices.Select(static c => c.IsOn));
        Assert.Equal(TimeSpan.Zero, _rig.Store.Data.LockAfter);
    });

    private static NoticeRow Row(string name, bool on) =>
        new(ComputerId.Create(name).Value, name, "line", on, new PhoneCommand(static () => { }));
}
