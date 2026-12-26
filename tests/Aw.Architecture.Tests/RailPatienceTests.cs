using System.Reflection;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launches;

namespace Aw.Architecture.Tests;

/// <summary>The app sees no launch rules, so the two numbers are compared here.</summary>
[Lane(TestLane.Unit)]
public sealed class RailPatienceTests
{
    [Fact]
    public void The_rail_waits_longer_than_a_launch_can_take()
    {
        var hub = Assembly.Load("Aw.Sindri.Ui").GetType("Aw.Sindri.Ui.ViewModels.Board.BoardHubViewModel", throwOnError: true)!;
        var patience = (TimeSpan)hub.GetField("DefaultRailPatience", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        Assert.True(patience > LaunchRules.Deadline + LaunchRules.StopGrace, $"the rail gives up after {patience}");
    }
}
