using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

[Trait("Lane", "unit")]
public sealed class ConnectingTests
{
    [Fact]
    public void Steps_tick_in_the_order_the_link_takes_them()
    {
        var view = Connecting();
        view.Follow(LinkPhase.Reaching);
        Assert.Equal(["> Reaching studio-mac.local", "Signing in as joi", "Checking Sindri", "Opening the connection", "Pairing this phone"], Lines(view));
        view.Follow(LinkPhase.OpeningPort);
        Assert.Equal(["x Reached studio-mac.local", "x Signed in as joi", "x Checking Sindri", "> Opening the connection", "Pairing this phone"], Lines(view));
    }

    [Fact]
    public void The_second_dial_of_a_password_sign_in_unticks_nothing()
    {
        var view = Connecting();
        view.Follow(LinkPhase.InstallingKey);
        view.Follow(LinkPhase.Reaching);
        Assert.Equal("x Reached studio-mac.local", Lines(view)[0]);
        Assert.Equal("> Signing in as joi", Lines(view)[1]);
    }

    private static ConnectingViewModel Connecting() => new(PhoneRig.Studio, static () => Task.CompletedTask);

    private static string[] Lines(ConnectingViewModel view) => [.. view.Steps.Select(static s => (s.IsDone ? "x " : s.IsNow ? "> " : string.Empty) + s.Text)];
}
