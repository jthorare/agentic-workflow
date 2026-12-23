using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Ids;

public sealed class DeviceIdTests
{
    private const string Valid = "dev_0192f0c1a2b37c4d8e9f00112233aabb";
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(IdsJsonContext.Default);

    [Fact, Trait("Lane", "unit")]
    public void DeviceId_round_trips_json()
    {
        var id = DeviceId.From(Valid);

        var back = AwJson.Deserialize<DeviceIdHolder>(AwJson.Serialize(new DeviceIdHolder(id), _json), _json);

        Assert.True(back.IsSuccess);
        Assert.Equal(id, back.Value.Id);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("{\"id\":\"dev_0192F0C1A2B37C4D8E9F00112233AABB\"}")]
    [InlineData("{\"id\":\"dev_0192f0c1a2b37c4d8e9f00112233aab\"}")]
    [InlineData("{\"id\":\"dev_0192f0c1a2b37c4d8e9f00112233aabbc\"}")]
    [InlineData("{\"id\":\"dev_0192f0c1a2b37c4d8e9f00112233aabg\"}")]
    [InlineData("{\"id\":\"prp_0192f0c1a2b37c4d8e9f00112233aabb\"}")]
    [InlineData("{\"id\":\"dev_0192f0c1a2b37c4d8e9f00112233aabb\\n\"}")]
    [InlineData("{}")]
    [InlineData("{\"id\":null}")]
    public void Invalid_missing_or_null_is_AW_KERNEL_001(string json)
    {
        var read = AwJson.Deserialize<DeviceIdHolder>(Encoding.UTF8.GetBytes(json), _json);

        Assert.True(read.IsError);
        Assert.Equal(KernelErrors.Invalid.Code, read.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_new_id_is_dev_and_32_hex_digits_and_two_ids_differ()
    {
        var ids = new SequentialIdGenerator();

        var first = DeviceId.New(ids);
        var second = DeviceId.New(ids);

        Assert.True(DeviceId.TryParse(first.Value, provider: null, out _));
        Assert.Equal(4 + 32, first.Value.Length);
        Assert.NotEqual(first, second);
    }
}
