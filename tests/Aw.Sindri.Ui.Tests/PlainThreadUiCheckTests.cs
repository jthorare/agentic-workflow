using System.Reflection;
using Avalonia.Media;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Xunit.v3;

namespace Aw.Sindri.Ui.Tests;

/// <summary><see cref="PlainThreadUiCheckAttribute"/> names a test that makes an Avalonia object on a plain thread, and no other (#6920).</summary>
[Lane(TestLane.Unit)]
[Collection(HeadlessWindows.Name)]   // why: the planted touch takes the UI thread for a moment, so it runs alone and gives the thread back
public sealed class PlainThreadUiCheckTests
{
    private static readonly FieldInfo _uiThread = typeof(Dispatcher).GetField("s_uiThread", BindingFlags.NonPublic | BindingFlags.Static)!;

    [Fact]
    public void An_Avalonia_object_on_a_plain_thread_is_named() =>
        Assert.Contains(PlainThreadUiCheckAttribute.Advice, Checked(static () => _ = new SolidColorBrush())?.Message ?? string.Empty, StringComparison.Ordinal);

    // why: a project that lost the line in its project file would be green with nothing checked
    [Fact]
    public void The_check_is_on_in_this_assembly() =>
        Assert.NotNull(typeof(PlainThreadUiCheckTests).Assembly.GetCustomAttribute<PlainThreadUiCheckAttribute>());

    [Fact]
    public void A_test_without_one_passes() => Assert.Null(Checked(static () => { }));

    [Fact]
    public void A_second_one_on_the_same_thread_is_named_too()
    {
        Exception? second = null;
        OnAPlainThread(() =>
        {
            _ = Run(static () => _ = new SolidColorBrush());
            second = Run(static () => _ = new SolidColorBrush());
        });

        Assert.NotNull(second);
    }

    private static Exception? Checked(Action body)
    {
        Exception? failed = null;
        OnAPlainThread(() => failed = Run(body));
        return failed;
    }

    // One test's run under the check, on the calling thread.
    private static Exception? Run(Action body)
    {
        var check = new PlainThreadUiCheckAttribute();
        var method = typeof(PlainThreadUiCheckTests).GetMethod(nameof(A_test_without_one_passes))!;
        var test = (IXunitTest)TestContext.Current.Test!;
        check.Before(method, test);
        body();
        return Record.Exception(() => check.After(method, test));
    }

    private static void OnAPlainThread(Action body)
    {
        var owner = _uiThread.GetValue(null);
        var thread = new Thread(() => body());
        thread.Start();
        thread.Join();
        _uiThread.SetValue(null, owner);
    }
}
