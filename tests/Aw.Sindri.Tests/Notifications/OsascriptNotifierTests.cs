using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Notifications;

/// <summary>What a Mac banner's exit code tells Sindri, over a terminal-notifier that is a shell script.</summary>
[Lane(TestLane.Integration)]
public sealed class OsascriptNotifierTests : IDisposable
{
    private const string Link = "card/brd-1/crd-1";

    private readonly string _dir = Directory.CreateTempSubdirectory("aw-banner-").FullName;
    private readonly BannerRefusals _refusals = new();
    private readonly Warnings _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Notifications_that_are_off_are_warned_about_once_until_a_banner_shows_again()
    {
        var notifier = Notifier();

        Ends(3);
        await notifier.Show("Sindri", "waits", Link, Token);
        await notifier.Show("Sindri", "waits", Link, Token);
        Assert.True(_refusals.Off);
        Assert.Contains("System Settings > Notifications", Assert.Single(_log.Messages), StringComparison.Ordinal);

        Ends(0);
        await notifier.Show("Sindri", "waits", Link, Token);
        Assert.False(_refusals.Off);

        Ends(3);
        await notifier.Show("Sindri", "waits", Link, Token);
        Assert.Equal(2, _log.Messages.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Another_failure_says_nothing_about_the_setting(int code)
    {
        Ends(code);

        await Notifier().Show("Sindri", "waits", Link, Token);

        Assert.False(_refusals.Off);
        Assert.Empty(_log.Messages);
    }

    private OsascriptNotifier Notifier() => new(isMacOs: true, _ => Script, "sindri-ui", _refusals, _log);

    private string Script => Path.Combine(_dir, "terminal-notifier");

    private void Ends(int code)
    {
        File.WriteAllText(Script, string.Create(CultureInfo.InvariantCulture, $"#!/bin/sh\nexit {code}\n"));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private sealed class Warnings : ILogger<OsascriptNotifier>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
