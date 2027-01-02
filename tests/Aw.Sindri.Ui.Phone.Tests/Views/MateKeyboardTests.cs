using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Typing to the Mate with the keyboard up (issue 5668): the box and Send have the first claim on the room that is left.</summary>
[Trait("Lane", "integration")]
public sealed class MateKeyboardTests
{
    private const string SixLines = "Look at the pull request for the shop, check why the build is red since this morning, fix it when it is only the format, and tell me first when it is anything else. Then close the old branch and write down what you did, please.";

    public static MatrixTheoryData<string, bool, double> Cases => new(["9-mate", "9d-mate-working", "9e-mate-asks", "9j-mate-command", "9g-mate-new-conversation"], [false, true], [1, 1.5]);

    [Theory]
    [MemberData(nameof(Cases))]
    public Task Send_is_whole_and_above_the_keyboard(string fixture, bool open, double text) => OnUi(() =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
            var view = new PhoneView();
            view.Slot.Content = PhoneFixtures.Make(fixture);
            var window = new Window { Width = width, Height = height, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var box = window.GetVisualDescendants().OfType<TextBox>().Single(static b => string.Equals(AutomationProperties.GetName(b), "Message Mate", StringComparison.Ordinal));
            var keep = box.Text;
            Assert.True(box.Focus());
            box.Text = string.IsNullOrEmpty(keep) ? SixLines : keep;

            view.Fit(default, height * 0.4);
            Dispatcher.UIThread.RunJobs();

            var send = window.GetVisualDescendants().OfType<Button>().Single(IsSend);
            AssertWhole(send, window, height * 0.6);
            AssertWhole(box, window, height * 0.6);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    // The longest line there is: a refused text comes back into the box, and Sindri's reason stands above it.
    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, 1.5)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, 1.5)]
    public Task Send_is_whole_under_a_long_refusal_too(double width, double height, double text) => OnUi(() =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            var chat = new ChatTalk(
                static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "working", [new(1, "mate", DateTimeOffset.UnixEpoch, SixLines)])),
                static (_, _) => Task.FromResult<Result<MateMessageResult>>(new Error("SND-MATE-013", ErrorKind.Unavailable, SixLines)),
                new StillClock(), MateChatWords.Subject);
            chat.Shown(on: true);

            // what a 40% keyboard and the rows above the chat leave of the closed phone, by the review's estimate
            var window = new Window { Width = width, Height = height * 0.29, Content = new ChatView { DataContext = chat } };
            window.Show();
            chat.Draft = SixLines;
            chat.Send.Execute(parameter: null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(SixLines, chat.Draft);
            Assert.StartsWith("Not sent: ", chat.Note, StringComparison.Ordinal);
            AssertWhole(window.GetVisualDescendants().OfType<Button>().Single(IsSend), window, window.Height);
            AssertWhole(window.GetVisualDescendants().OfType<TextBox>().Single(), window, window.Height);
            chat.Shown(on: false);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    private static bool IsSend(Button button) => button.IsEffectivelyVisible && string.Equals(button.Content as string, "Send", StringComparison.Ordinal);

    // Whole: every point of it is inside all that holds it, so nothing cuts it.
    private static void AssertWhole(Control control, Window window, double edge)
    {
        var top = control.TranslatePoint(default, window)!.Value.Y;
        var bottom = top + control.Bounds.Height;
        Assert.True(top >= 0 && bottom <= edge + 0.5 && control.Bounds.Height >= 44, string.Create(CultureInfo.InvariantCulture, $"{control.GetType().Name} is at {top} to {bottom}, and the keyboard starts at {edge}"));
        foreach (var holder in control.GetVisualAncestors().OfType<Control>().Where(static c => c is DockPanel or UserControl))
        {
            var from = holder.TranslatePoint(default, window)!.Value.Y;
            Assert.True(top >= from - 0.5 && bottom <= from + holder.Bounds.Height + 0.5, string.Create(CultureInfo.InvariantCulture, $"{control.GetType().Name} at {top} to {bottom} is cut by {holder.GetType().Name} at {from} to {from + holder.Bounds.Height}"));
        }
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateKeyboardTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
