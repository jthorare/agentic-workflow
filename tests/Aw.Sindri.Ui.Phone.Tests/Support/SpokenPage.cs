using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>One page with a polite and an assertive text, and what is said of it.</summary>
internal sealed class SpokenPage : IDisposable
{
    private readonly Window _window;
    private readonly SpokenMarks _marks;

    internal SpokenPage()
    {
        Rows = new StackPanel { Children = { Polite, Urgent } };
        Page = new UserControl { Content = Rows };
        var view = new Panel { Children = { Page } };
        _window = new Window { Width = 381, Height = 600, Content = view };
        _window.Show();
        Voice = new PhoneVoice((words, interrupts) => Said.Add((words, interrupts)), Clock);
        _marks = new SpokenMarks(view, Voice, () => Covered);
    }

    internal TextBlock Polite { get; } = Marked(AutomationLiveSetting.Polite);

    internal TextBlock Urgent { get; } = Marked(AutomationLiveSetting.Assertive);

    internal StackPanel Rows { get; }

    internal UserControl Page { get; }

    internal PhoneVoice Voice { get; }

    internal FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

    internal List<(string Words, bool Interrupts)> Said { get; } = [];

    internal bool Covered { get; set; }

    internal void Look()
    {
        Dispatcher.UIThread.RunJobs();
        _marks.Look();
    }

    // the page has been up for a while
    internal void Open()
    {
        Look();
        Clock.Advance(TimeSpan.FromSeconds(2));
    }

    // the second passes, and what was kept back is looked at again
    internal void Wait()
    {
        Clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose() => _window.Close();
}

    internal static TextBlock Marked(AutomationLiveSetting live)
    {
        var text = new TextBlock();
        AutomationProperties.SetLiveSetting(text, live);
        return text;
    }
}
