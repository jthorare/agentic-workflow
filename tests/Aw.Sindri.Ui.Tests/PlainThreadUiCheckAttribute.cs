using System.Reflection;
using Avalonia.Threading;
using Xunit.v3;

namespace Aw.Sindri.Ui.Tests;

/// <summary>
/// Fails, by its own name, a test that makes an Avalonia object or a dispatcher on its own thread instead of on the headless session's. Such a thread can become the UI thread between two isolated
/// apps, and then the next headless test fails with "a different thread owns it" (#1640, #6920). What it reads belongs to one thread, so tests in parallel do not disturb it. A test that ends on
/// another thread than it began on (after an await) is not checked. Each test project that compiles this file turns it on in its project file.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class PlainThreadUiCheckAttribute : BeforeAfterTestAttribute
{
    internal const string Advice = "made an Avalonia object or a dispatcher on a plain thread, which can take the UI thread from the next headless test (#6920): do it inside HeadlessUnitTestSession.Dispatch.";

    private static readonly FieldInfo _ofThisThread = Field("s_currentThreadDispatcher");
    private static readonly FieldInfo _ofEveryThread = Field("s_dispatchers");
    private static readonly FieldInfo _uiThread = Field("s_uiThread");

    // why: the table has two 'Remove' methods, so the one with the key alone is named
    private static readonly MethodInfo _remove = _ofEveryThread.FieldType.GetMethod("Remove", [typeof(Thread)])
        ?? throw new InvalidOperationException("Avalonia has no Dispatcher.s_dispatchers.Remove(Thread) any more: PlainThreadUiCheckAttribute needs another way to see a plain thread's dispatcher.");

    // why: the test that runs on this thread now. A test that hopped here after an await finds another name, or none, and is left alone
    [ThreadStatic]
    private static string? _began;

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        // why: a thread that already has a dispatcher registers no second one, so each test starts with none
        _ = Forget();
        _began = test.UniqueID;
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (string.Equals(_began, test.UniqueID, StringComparison.Ordinal) && Forget())
        {
            throw new InvalidOperationException($"{test.TestDisplayName} {Advice}");
        }
    }

    // Takes this thread's dispatcher out of Avalonia, and the UI thread back when this thread took it. False when it has none.
    private static bool Forget()
    {
        if (_ofThisThread.GetValue(obj: null) is null)
        {
            return false;
        }

        // why: Avalonia keeps a thread's dispatcher in two places and throws "already has a dispatcher" when only one is cleared
        var mine = Dispatcher.FromThread(Thread.CurrentThread);
        if (mine is not null && ReferenceEquals(_uiThread.GetValue(obj: null), mine))
        {
            _uiThread.SetValue(obj: null, value: null);
        }

        _ = _remove.Invoke(_ofEveryThread.GetValue(obj: null), [Thread.CurrentThread]);
        _ofThisThread.SetValue(obj: null, value: null);
        return true;
    }

    private static FieldInfo Field(string name) =>
        typeof(Dispatcher).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException($"Avalonia has no Dispatcher.{name} any more: PlainThreadUiCheckAttribute needs another way to see a plain thread's dispatcher.");
}
