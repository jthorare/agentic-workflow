using System.Reflection;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests;

/// <summary>#5671: a regex of the app never runs out of time while a page is made. A wall-clock limit also ends a short match on a busy computer, and the exception then breaks the page.</summary>
[Lane(TestLane.Unit)]
public sealed class RegexClockTests
{
    private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    [Fact]
    public void No_regex_of_the_app_can_throw_for_running_out_of_time()
    {
        var regexes = typeof(Labels).Assembly.GetTypes().Where(static t => !t.ContainsGenericParameters).SelectMany(Regexes).ToList();

        Assert.NotEmpty(regexes);
        Assert.Empty(regexes.Where(static r => r.Regex.MatchTimeout != Regex.InfiniteMatchTimeout || !r.Regex.Options.HasFlag(RegexOptions.NonBacktracking)).Select(static r => r.Name));
    }

    private static IEnumerable<(string Name, Regex Regex)> Regexes(Type type) =>
        type.GetProperties(Statics).Where(static p => IsRegex(p.PropertyType)).Select(p => (type.FullName + "." + p.Name, (Regex)p.GetValue(obj: null)!))   // why: a static regex is never null
            .Concat(type.GetFields(Statics).Where(static f => IsRegex(f.FieldType)).Select(f => (type.FullName + "." + f.Name, (Regex)f.GetValue(obj: null)!)));   // why: as above

    private static bool IsRegex(Type type) => typeof(Regex).IsAssignableFrom(type);
}
