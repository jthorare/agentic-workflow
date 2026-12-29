using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>Home's split keys as the window routes them (home spec §7.4): digits and brackets reach the Home rows.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeSplitKeysTests : IDisposable
{
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly InMemoryPreferencesStore _preferences = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _stop.Dispose();

    [Fact]
    public async Task A_digit_jumps_to_a_split_and_a_bracket_steps_from_it() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HomeSplitKeysTests).Assembly)
            .Dispatch(async () =>
            {
                _records.Write(A.Record());
                var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_preferences), new FakeClipboard());
                await shell.Restore(Token);
                var window = new ShellWindow { DataContext = shell };
                try
                {
                    window.Show();
                    _ = shell.Run(_stop.Token);
                    await Until(() => shell.State == ShellState.Normal);
                    await shell.ShowHomeAsRows(rows: true);
                    await Until(() => shell.HomeRows.Tabs.Count > 0);

                    Press(window, Key.D2);
                    Assert.Equal(HomeSplit.Reviews, shell.HomeRows.Split);

                    Press(window, Key.OemCloseBrackets);
                    Assert.Equal(HomeSplit.Messages, shell.HomeRows.Split);

                    Press(window, Key.D1);
                    var filter = window.GetVisualDescendants().OfType<ComboBox>().First(static c => c.IsEffectivelyVisible && c.DataContext is HomeRowFilter);
                    Assert.True(filter.Focus(NavigationMethod.Tab));
                    filter.IsDropDownOpen = true;
                    Dispatcher.UIThread.RunJobs();
                    Press(window, Key.D2);
                    Press(window, Key.OemCloseBrackets);
                    Assert.Equal(HomeSplit.All, shell.HomeRows.Split);
                }
                finally
                {
                    await _stop.CancelAsync();
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            }, Token);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(done());
    }

    private static void Press(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, keySymbol: null);
        Dispatcher.UIThread.RunJobs();
    }
}
