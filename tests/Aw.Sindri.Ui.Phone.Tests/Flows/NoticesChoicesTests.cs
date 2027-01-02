using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The switches that hold for every computer.</summary>
[Trait("Lane", "unit")]
public sealed class NoticesChoicesTests
{
    private readonly NoticesRig _rig = new();

    private PhoneRig Phone => _rig.Phone;

    [Fact]
    public void A_connected_computer_hears_of_another_choice_at_once() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();

        await page.Choices.TogglePrReady.Run();
        await _rig.Told(calls: 2);

        Assert.False(page.Choices.PrReady);
        Assert.Equal(new NoticeKinds(PrReady: false), Phone.Store.Data.Notices);
        Assert.Contains("\"prReady\":false", Phone.Sindri.Bodies[^1], StringComparison.Ordinal);
    });

    [Fact]
    public void Replies_to_the_Mate_ask_for_the_owner_when_turned_on_and_not_when_turned_off() => Phone.Run(async () =>
    {
        var page = await _rig.Open();
        Phone.Lock.Passes = false;
        await page.Choices.ToggleReplies.Run();
        Assert.False(page.Choices.Replies || Phone.Store.Data.MateReplies);

        Phone.Lock.Passes = true;
        await page.Choices.ToggleReplies.Run();
        Assert.True(page.Choices.Replies && Phone.Store.Data.MateReplies);
        Assert.Contains(Phone.Notices.Offered[^1].Actions, static a => a.TakesText);

        Phone.Lock.Passes = false;
        await page.Choices.ToggleReplies.Run();
        Assert.False(Phone.Store.Data.MateReplies);
        Assert.DoesNotContain(Phone.Notices.Offered[^1].Actions, static a => a.TakesText);
    });
}
