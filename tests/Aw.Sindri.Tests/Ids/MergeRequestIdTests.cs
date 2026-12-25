using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Ids;

public sealed class MergeRequestIdTests
{
    private const string Uuid = "3f2b8a10-5c1e-4d7a-9b61-0a4c2e8f9d11";

    [Fact, Trait("Lane", "unit")]
    public void MergeRequestId_round_trips_json_as_a_plain_string()
    {
        var options = AwJson.CreateOptions(IdsJsonContext.Default);
        var id = MergeRequestId.From(Uuid);

        var json = AwJson.Serialize(new MergeRequestIdHolder(id), options);
        var back = AwJson.Deserialize<MergeRequestIdHolder>(json, options);

        Assert.Contains($"\"{Uuid}\"", Encoding.UTF8.GetString(json), StringComparison.Ordinal);
        Assert.True(back.IsSuccess);
        Assert.Equal(id, back.Value.Id);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("{\"id\":\"3F2B8A10-5C1E-4D7A-9B61-0A4C2E8F9D11\"}")]
    [InlineData("{\"id\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"id\":\"3f2b8a105c1e4d7a9b610a4c2e8f9d11\"}")]
    [InlineData("{\"id\":\"\"}")]
    [InlineData("{}")]
    [InlineData("{\"id\":null}")]
    public void Invalid_missing_or_null_is_AW_KERNEL_001(string json)
    {
        var read = AwJson.Deserialize<MergeRequestIdHolder>(Encoding.UTF8.GetBytes(json), AwJson.CreateOptions(IdsJsonContext.Default));

        Assert.True(read.IsError);
        Assert.Equal(KernelErrors.Invalid.Code, read.Error.Code);
    }
}
