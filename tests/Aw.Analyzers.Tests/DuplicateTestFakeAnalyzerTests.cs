using System.Globalization;
using Aw.Kernel.Testing;

namespace Aw.Analyzers.Tests;

[Lane(TestLane.Unit)]
public sealed class DuplicateTestFakeAnalyzerTests
{
    private const string Ports = """
        using System;
        using System.Threading.Tasks;
        using Aw.Sindri.Core.Profile;
        using Aw.Sindri.Core.Commands;
        namespace Aw.Sindri.Core.Profile { public interface IApprovedProfile { ValueTask<string?> Latest(); } }
        namespace Aw.Sindri.Core.Commands { public interface ICallerContextAccessor { string? Current { get; } } }
        """;

    [Theory]
    [InlineData("private sealed class FixedProfile(string profile) : IApprovedProfile { public ValueTask<string?> Latest() => ValueTask.FromResult<string?>(profile); }", "InMemoryProfiles")]
    [InlineData("internal sealed class NoProfile : IApprovedProfile { public ValueTask<string?> Latest() { return new((string?)null); } }", "InMemoryProfiles")]
    [InlineData("private sealed class FixedCaller(string caller) : ICallerContextAccessor { public string? Current { get; } = caller; }", "FixedCallerContextAccessor")]
    [InlineData("private sealed class Approved : ICallerContextAccessor { public string? Current => null; }", "FixedCallerContextAccessor")]
    public async Task A_new_constant_double_names_the_shared_fake(string declaration, string replacement)
    {
        var source = Ports + "\nclass Example\n{\n" + declaration + "\n}";
        var diagnostics = await AnalyzerHarness.Diagnostics(new DuplicateTestFakeAnalyzer(), "Aw.Sindri.Tests", ("Example.cs", source));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("AW1012", diagnostic.Id);
        Assert.Equal(9, diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1);
        Assert.Contains(replacement, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.EndsWith("/csharp-testing.md", diagnostic.Descriptor.HelpLinkUri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Aw.Sindri.Testing")]
    [InlineData("Aw.Sindri.Features")]
    public async Task Only_test_assemblies_are_checked(string assembly)
    {
        var source = Ports + "\ninternal class Caller : ICallerContextAccessor { public string? Current => null; }";
        Assert.Empty(await AnalyzerHarness.Run(new DuplicateTestFakeAnalyzer(), assembly, source));
    }

    [Fact]
    public async Task Behavioral_doubles_public_types_and_unrelated_ports_are_exempt()
    {
        const string source = """
            internal class ThrowingProfile : IApprovedProfile { public ValueTask<string?> Latest() => throw new Exception(); }
            internal class CountingApprovals : IApprovedProfile
            {
                int count;
                public ValueTask<string?> Latest() { count++; return default; }
            }
            internal class ObservingProfile(Func<string?> callback) : IApprovedProfile
            {
                public ValueTask<string?> Latest() => ValueTask.FromResult(callback());
            }
            internal class SwitchableApprovals(IApprovedProfile inner) : IApprovedProfile
            {
                public ValueTask<string?> Latest() => inner.Latest();
            }
            internal class Mutable : ICallerContextAccessor { public string? Current { get; set; } }
            public class Shared : ICallerContextAccessor { public string? Current => null; }
            namespace Other
            {
                interface ICallerContextAccessor { string? Current { get; } }
                internal class Unrelated : ICallerContextAccessor { public string? Current => null; }
            }
            """;
        Assert.Empty(await AnalyzerHarness.Run(new DuplicateTestFakeAnalyzer(), "Example.Tests", Ports + "\n" + source));
    }
}
