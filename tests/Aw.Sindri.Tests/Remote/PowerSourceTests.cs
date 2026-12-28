using Aw.Kernel.Testing;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Remote;

/// <summary>Mains power as macOS and Linux report it.</summary>
[Lane(TestLane.Unit)]
public sealed class PowerSourceTests
{
    [Theory]
    [InlineData("Now drawing from 'AC Power'\n -InternalBattery-0 (id=1)\t80%; charging;", true)]
    [InlineData("Now drawing from 'Battery Power'\n -InternalBattery-0 (id=1)\t80%; discharging;", false)]
    [InlineData("", false)]
    public void Pmset_names_the_source(string answer, bool onPower) => Assert.Equal(onPower, PowerSource.FromPmset(answer));

    [Theory]
    [InlineData("", true)]                                                  // a desktop lists no supply
    [InlineData("AC:Mains:1: BAT0:Battery::", true)]
    [InlineData("AC:Mains:0: BAT0:Battery::", false)]
    [InlineData("BAT0:Battery:: usb:USB:1:", true)]                         // charging over USB-C
    [InlineData("mouse:Battery::Device", true)]                             // a desktop with a wireless mouse
    [InlineData("AC:Mains:0: BAT0:Battery:: mouse:Battery::Device", false)]
    public void Linux_lists_its_supplies(string supplies, bool onPower)
    {
        using var home = new TempHome();
        foreach (var parts in supplies.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static s => s.Split(':')))
        {
            var folder = Directory.CreateDirectory(Path.Combine(home.Path, parts[0])).FullName;
            foreach (var (name, text) in new[] { ("type", parts[1]), ("online", parts[2]), ("scope", parts[3]) }.Where(static f => f.Item2.Length > 0))
            {
                File.WriteAllText(Path.Combine(folder, name), text + "\n");
            }
        }

        Assert.Equal(onPower, PowerSource.FromLinux(home.Path));
    }

    [Fact]
    public void The_hold_ends_with_serves_process_and_asks_for_idle_sleep_only()
    {
        Assert.Equal(["/usr/bin/caffeinate", "-i", "-w", "42"], SystemSleepGuard.Command(isMacOs: true, 42));
        Assert.Equal(["/usr/bin/systemd-inhibit", "--what=idle", "--who=Sindri", "--why=Remote access is on", "--mode=block", "/usr/bin/tail", "--pid=42", "-f", "/dev/null"],
            SystemSleepGuard.Command(isMacOs: false, 42));
    }
}
