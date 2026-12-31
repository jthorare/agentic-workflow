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
}
