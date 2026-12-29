using System.Net;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A computer that stores the address and says that it can't send.</summary>
[Trait("Lane", "unit")]
public sealed class NoticesNoKeyTests
{
    private const string NoKey = "Has no Apple key yet. See its Sindri settings.";
    private const string Tells = "Tells this phone when a question waits";

    private readonly NoticesRig _rig = new();

    private PhoneRig Phone => _rig.Phone;

    [Fact]
    public void The_row_says_so_and_the_switch_stays_on() => Phone.Run(async () =>
    {
        Says("""{"canSend":false}""");

        var page = await _rig.TurnOnWhileConnected();

        Assert.Equal((true, NoKey, false), (Assert.Single(page.Rows).IsOn, page.Rows[0].Line, page.CanTryAgain));
        Assert.True(page.Rows[0].IsFault);
        Assert.Equal((true, true), (_rig.Saved.MayHoldAddress, _rig.Saved.LacksAppleKey));
        var restarted = PhoneStorage.ReadPhone(PhoneStorage.Write(Phone.Store.Data)).Data!.Computers[0];
        Assert.Equal(NoKey, PhoneLabels.NoticeLine(restarted, fault: null));
    });

    [Theory]
    [InlineData("""{"canSend":true}""")]
    [InlineData("{}")]
    [InlineData("not JSON")]
    public void Any_other_answer_reads_as_on(string body) => Phone.Run(async () =>
    {
        Says(body);

        var page = await _rig.TurnOnWhileConnected();

        Assert.Equal((Tells, false), (Assert.Single(page.Rows).Line, _rig.Saved.LacksAppleKey));
    });

    [Fact]
    public void Once_the_computer_has_a_key_the_next_connect_says_so() => Phone.Run(async () =>
    {
        Says("""{"canSend":false}""");
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        Says("""{"canSend":true}""");

        await _rig.Disconnect();
        await _rig.Visit();
        await _rig.Told(2);

        page = await _rig.Open();
        Assert.Equal((Tells, false), (Assert.Single(page.Rows).Line, _rig.Saved.LacksAppleKey));
        Assert.False(page.Rows[0].IsFault);
    });

    [Fact]
    public void Turning_it_off_takes_the_address_back_and_forgets_about_the_key() => Phone.Run(async () =>
    {
        Says("""{"canSend":false}""");
        var page = await _rig.TurnOnWhileConnected();

        await _rig.Flip(page);

        Assert.Equal((false, "Off", false), (Assert.Single(page.Rows).IsOn, page.Rows[0].Line, _rig.Saved.LacksAppleKey));
    });

    [Fact]
    public void A_failed_call_after_no_key_says_that_it_failed_and_the_next_connect_reads_right() => Phone.Run(async () =>
    {
        Says("""{"canSend":false}""");
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        Phone.Sindri.Drop(NoticesRig.Set);

        await _rig.Disconnect();
        await _rig.Visit();
        await _rig.Told(2);
        page = await _rig.Open();

        Assert.Equal("It didn't get the address. Tried again at the next connect.", Assert.Single(page.Rows).Line);
        await page.Back.Run();
        Says("""{"canSend":false}""");

        await _rig.Disconnect();
        await _rig.Visit();
        await _rig.Told(3);
        page = await _rig.Open();

        Assert.Equal(NoKey, Assert.Single(page.Rows).Line);
    });

    private void Says(string body) => Phone.Sindri.On(NoticesRig.Set, body, HttpStatusCode.OK);
}
