using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Notifications;

namespace Aw.Sindri.Tests.Notifications;

/// <summary>A Linux banner's click, over a notify-send and an app that are shell scripts: the click starts the app with the link, and the waiting process never outlives its banner or serve.</summary>
[Lane(TestLane.Integration)]
public sealed class NotifySendNotifierTests : IDisposable
{
    private const string Link = "card/brd-1/crd-1";

    // records how it was called; with an action it waits, unless the test says the banner was clicked or closed
    private static readonly string _notifySend = string.Join(
        '\n',
        "#!/bin/sh",
        "dir=$(dirname \"$0\")",
        "if [ \"$1\" = \"--help\" ]; then cat \"$dir/help\"; exit 0; fi",
        "echo $$ > \"$dir/pid\"",
        "printf '%s\\n' \"$@\" > \"$dir/args.tmp\" && mv \"$dir/args.tmp\" \"$dir/args\"",
        "case \"$*\" in *--action=*) ;; *) exit 0 ;; esac",
        "if [ -f \"$dir/click\" ]; then echo default; exit 0; fi",
        "if [ -f \"$dir/close\" ]; then exit 0; fi",
        "exec sleep 60",
        "");

    private static readonly string _app = string.Join(
        '\n',
        "#!/bin/sh",
        "dir=$(dirname \"$0\")",
        "printf '%s' \"$*\" > \"$dir/opened.tmp\" && mv \"$dir/opened.tmp\" \"$dir/opened\"",
        "");

    private readonly string _dir = Directory.CreateTempSubdirectory("aw-banner-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task A_click_starts_the_app_with_the_link()
    {
        using var notifier = Notifier("--action", "click");

        await notifier.Show("Sindri", "Plan the route waits for you.", Link, Token);

        Assert.Equal(Link, await Written("opened"));
        Assert.Contains("--action=default=Open", await Written("args"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_banner_closed_without_a_click_opens_nothing()
    {
        using var notifier = Notifier("--action", "close");

        await notifier.Show("Sindri", "Plan the route waits for you.", Link, Token);

        await Ended();
        await Task.Delay(200, Token);
        Assert.False(File.Exists(Path.Combine(_dir, "opened")));
    }

    [Fact]
    public async Task The_waiting_process_ends_when_serve_stops()
    {
        using (var notifier = Notifier("--action"))
        {
            await notifier.Show("Sindri", "Plan the route waits for you.", Link, Token);   // returns while the banner is up
            _ = await Written("args");
        }

        await Ended();
    }

    [Theory]
    [InlineData("-u, --urgency=LEVEL", Link)]
    [InlineData("--action", "card/x; echo hi")]
    public async Task Without_actions_or_a_safe_link_the_banner_has_no_click(string help, string link)
    {
        using var notifier = Notifier(help);

        await notifier.Show("Sindri", "Plan the route waits for you.", link, Token);

        Assert.DoesNotContain("--action", await Written("args"), StringComparison.Ordinal);
    }

    private NotifySendNotifier Notifier(string help, string? outcome = null)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the stand-ins are shell scripts");
        File.WriteAllText(Path.Combine(_dir, "help"), help);
        if (outcome is not null)
        {
            File.WriteAllText(Path.Combine(_dir, outcome), string.Empty);
        }

        var notifySend = Script("notify-send", _notifySend);
        return new NotifySendNotifier(_ => notifySend, Script("sindri-ui", _app));
    }

    private string Script(string name, string body)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }

    private async Task<string> Written(string name)
    {
        var path = Path.Combine(_dir, name);
        await Until(() => File.Exists(path));
        return await File.ReadAllTextAsync(path, Token);
    }

    private async Task Ended()
    {
        var pid = int.Parse(await Written("pid"), System.Globalization.CultureInfo.InvariantCulture);
        await Until(() => !Alive(pid));
    }

    private static bool Alive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(condition(), "it never happened");
    }
}
