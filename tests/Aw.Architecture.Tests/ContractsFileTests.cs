using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-CONTRACTS-001: Features *Contracts.cs files declare only record, record struct, or enum DTOs.</summary>
[Trait("Lane", "integration")]
public sealed class ContractsFileTests
{
    [Fact]
    public void Every_features_contracts_file_declares_only_records_and_enums() =>
        Verify.None(ContractsFileRules.CheckDirectory(Path.Combine(Solution.RepoRoot, "src")));

    [Fact]
    public void ContractsFileRule_AllowsRecordsAndRejectsServices()
    {
        var validSource = string.Join(
            '\n',
            "namespace Aw.Demo.Features.Sample;",
            "public sealed record SampleRequest(string Id);",
            "public sealed record class SampleResponse(SampleState State);",
            "public readonly record struct SampleCursor(int Offset);",
            "public sealed record GenericEnvelope<T>(T Value) where T : class;",
            "public enum SampleState { Pending, Done }");

        Verify.None(ContractsFileRules.CheckSource("src/Demo/Aw.Demo.Features/Sample/SampleContracts.cs", validSource));

        var invalidSource = string.Join(
            '\n',
            "namespace Aw.Demo.Features.Sample;",
            "public sealed record SampleRequest(string Id);",
            "internal sealed class SampleService { public string Handle(SampleRequest request) => request.Id; }");

        Verify.Exactly(
            ContractsFileRules.CheckSource("src/Demo/Aw.Demo.Features/Sample/SampleContracts.cs", invalidSource),
            ContractsFileRules.Id,
            "declares 'class SampleService'");
    }

    [Theory]
    [InlineData("public interface ISamplePort;", "declares 'interface ISamplePort'")]
    [InlineData("public readonly struct SampleBag(int Count);", "declares 'struct SampleBag'")]
    [InlineData("public delegate void SampleCallback(int count);", "declares 'delegate SampleCallback'")]
    public void Non_dto_declarations_in_contracts_files_are_rejected(string declaration, string expected)
    {
        var source = $"namespace Aw.Demo.Features.Sample;\n\n{declaration}\n";

        Verify.Exactly(
            ContractsFileRules.CheckSource("src/Demo/Aw.Demo.App/Features/Sample/SampleContracts.cs", source),
            ContractsFileRules.Id,
            expected);
    }

    [Theory]
    [InlineData("src/Demo/Aw.Demo.Features/Sample/SampleContracts.cs", true)]
    [InlineData("src/Demo/Aw.Demo.App/Features/Sample/SampleContracts.cs", true)]
    [InlineData("src/Demo/Aw.Demo.Core/SampleContracts.cs", false)]
    [InlineData("src/Demo/Aw.Demo.Features/Sample/SampleService.cs", false)]
    public void Contracts_file_path_matcher_covers_full_and_small_shapes(string path, bool expected) =>
        Assert.Equal(expected, ContractsFileRules.IsContractsFile(path));

    [Fact]
    public void Escaped_quotes_inside_interpolated_strings_cannot_hide_later_class_declarations()
    {
        var source = string.Join(
            '\n',
            "namespace Aw.Demo.Features.Sample;",
            "public sealed record SampleRequest(string? Id) { public string Escaped => $\"{Id ?? \"\\\"\"}\"; }",
            "internal sealed class HiddenService { }");

        Verify.Exactly(
            ContractsFileRules.CheckSource("src/Demo/Aw.Demo.Features/Sample/SampleContracts.cs", source),
            ContractsFileRules.Id,
            "declares 'class HiddenService'");
    }

    [Theory]
    [InlineData("public sealed record InvoiceDto(decimal Total) { public string Formatted => $\"{Total:#,##0.00}\"; }")]
    [InlineData("public sealed record LinkDto(string Id) { public string Formatted => $\"{Id:http://example.com}\"; }")]
    [InlineData("public sealed record CountDto(int Count) { public string Formatted => $\"{Count:0's}\"; }")]
    [InlineData("public sealed record FlagDto(bool Flag) { public string Formatted => $\"{(Flag ? \"yes\" : \"no\")}\"; }")]
    [InlineData("public sealed record AliasDto(int X) { public string Label => $\"{global::System.String.Join(\"}\", [X])}\"; }")]
    public void Interpolation_format_clauses_and_parenthesized_ternaries_cannot_hide_later_class_declarations(string recordLine)
    {
        var source = string.Join(
            '\n',
            "namespace Aw.Demo.Features.Sample;",
            recordLine,
            "internal sealed class HiddenService { }");

        Verify.Exactly(
            ContractsFileRules.CheckSource("src/Demo/Aw.Demo.Features/Sample/SampleContracts.cs", source),
            ContractsFileRules.Id,
            "declares 'class HiddenService'");
    }

    [Fact]
    public void Interpolated_raw_strings_with_commented_triple_quotes_cannot_hide_later_class_declarations()
    {
        var source = string.Join(
            '\n',
            "namespace Aw.Demo.Features.Sample;",
            "public sealed record RawDto(string? A)",
            "{",
            "    public string X => $\"\"\"",
            "        {",
            "            // \"\"\"",
            "            A",
            "        }",
            "        \"\"\";",
            "}",
            "internal sealed class HiddenService { }");

        Verify.Exactly(
            ContractsFileRules.CheckSource("src/Demo/Aw.Demo.Features/Sample/SampleContracts.cs", source),
            ContractsFileRules.Id,
            "declares 'class HiddenService'");
    }

    [Fact]
    public void CheckDirectory_scans_both_full_and_small_shapes_and_fails_on_missing_dir()
    {
        var root = Path.Combine(Path.GetTempPath(), "aw-contracts-dir-" + Path.GetRandomFileName());
        try
        {
            var fullValid = Path.Combine(root, "Demo", "Aw.Demo.Features", "Valid", "ValidContracts.cs");
            var smallInvalid = Path.Combine(root, "Small", "Aw.Small.App", "Features", "Bad", "BadContracts.cs");
            var coreIgnored = Path.Combine(root, "Demo", "Aw.Demo.Core", "CoreContracts.cs");
            _ = Directory.CreateDirectory(Path.GetDirectoryName(fullValid)!);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(smallInvalid)!);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(coreIgnored)!);

            File.WriteAllText(fullValid, "namespace Aw.Demo.Features.Valid;\npublic sealed record ValidRequest();\n");
            File.WriteAllText(smallInvalid, "namespace Aw.Small.App.Features.Bad;\ninternal sealed class BadService { }\n");
            File.WriteAllText(coreIgnored, "namespace Aw.Demo.Core;\ninternal sealed class IgnoredInCore { }\n");

            Verify.Exactly(
                ContractsFileRules.CheckDirectory(root),
                ContractsFileRules.Id,
                "src/Small/Aw.Small.App/Features/Bad/BadContracts.cs declares 'class BadService'");

            var missing = Path.Combine(root, "does-not-exist");
            _ = Assert.Throws<DirectoryNotFoundException>(() => ContractsFileRules.CheckDirectory(missing));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
