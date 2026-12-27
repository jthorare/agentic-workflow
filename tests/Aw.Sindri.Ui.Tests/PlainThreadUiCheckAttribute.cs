using System.Reflection;
using Xunit.v3;

[assembly: Aw.Sindri.Ui.Tests.PlainThreadUiCheck]

namespace Aw.Sindri.Ui.Tests;

/// <summary>
/// Fails, by its own name, a test that makes an Avalonia object or a dispatcher on its own thread instead of on the headless session's. Such a thread can become the UI thread between two isolated
/// apps, and then the next headless test fails with "a different thread owns it" (#1640, #6920). What it reads belongs to one thread, so tests in parallel do not disturb it. A test that ends on
/// another thread than it began on (after an await) is not checked.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class PlainThreadUiCheckAttribute : BeforeAfterTestAttribute
{
    internal const string Advice = "made an Avalonia object or a dispatcher on a plain thread, which can take the UI thread from the next headless test (#6920): do it inside HeadlessUnitTestSession.Dispatch.";

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
    }
}
