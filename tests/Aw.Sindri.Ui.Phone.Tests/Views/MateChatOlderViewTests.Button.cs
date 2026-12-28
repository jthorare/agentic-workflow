using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>The note of a failed read is a button (issue 7023): VoiceOver sends no scroll or finger, only a press.</content>
public sealed partial class MateChatOlderViewTests
{
    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Closed, 1.5)]
    [InlineData(Open, 1)]
    [InlineData(Open, 1.5)]
    public Task A_failed_read_is_tried_again_by_a_press_on_its_note(double width, double text) => OnUi(() =>
    {
        PhoneTextScale.Apply(Application.Current!.Resources, text);
        try
        {
            var computer = new Computer(80) { Fails = 1 };
            var (window, chat) = Show(width, computer);
            ToTop(window);

            var note = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(AutomationProperties.GetName(b), MateChatWords.OlderFailed, StringComparison.Ordinal));
            Assert.True(note.IsEffectivelyVisible);
            var at = note.TranslatePoint(default, window)!.Value;
            Assert.True(note.Bounds.Height >= 44 && at.X >= 0 && at.X + note.Bounds.Width <= width, $"the button is at {at} with size {note.Bounds.Size}");
            Fingers.Draw(window);
            var hit = window.InputHitTest(Fingers.Middle(window, note)) as Visual;
            Assert.True(hit is not null && (hit == note || note.IsVisualAncestorOf(hit)), $"a finger on the button finds {hit}");

            // what a double tap with VoiceOver does
            ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(note)).Invoke();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((2, 80), (computer.Asked.Count, chat.Lines.Count));
            Assert.False(note.IsEffectivelyVisible);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });
}
