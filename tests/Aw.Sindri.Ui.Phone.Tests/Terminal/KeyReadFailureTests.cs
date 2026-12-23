using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A keychain that refuses to hand out the phone's key is said, with a way to try again.</summary>
[Trait("Lane", "unit")]
public sealed class KeyReadFailureTests
{
    [Fact]
    public Task A_refused_key_read_shows_the_reason_and_Retry() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(KeyReadFailureTests).Assembly).Dispatch(
        async () =>
        {
            using var terminal = new PhoneTerminal(RemoteSindri.Terminals(new Locked(), ComputerId.Create("studio").Value), static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
            var window = new Window { Width = 381, Height = 678, Content = terminal.View };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            await terminal.Streaming;
            Dispatcher.UIThread.RunJobs();

            var words = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty);
            Assert.Contains(words, static w => w.Contains("keychain is locked", StringComparison.Ordinal));
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Retry", StringComparison.Ordinal));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    // the keychain itself refuses, so the phone's own credential source and connector are on the path
    private sealed class Locked : ILinkSecrets
    {
        public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken) =>
            ValueTask.FromException<StoredLink>(new CryptographicException("The keychain is locked."));

        public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
