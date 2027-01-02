using System.Text.Json;
using Aw.Kernel.Json;

namespace Aw.Sindri.Ui.Api;

internal sealed partial class SindriApiClient
{
    // Keep the type with the serialized bytes, including across a retry. Options stay local to HttpClient.
    private readonly record struct Payload(Type Type, byte[] Bytes)
    {
        internal static Payload From<T>(T value, JsonSerializerOptions options) =>
            new(typeof(T), AwJson.Serialize(value, options));
    }

    private static void SetContract<T>(HttpRequestMessage request, Type? body)
    {
        request.Options.Set(new HttpRequestOptionsKey<Type>("Sindri.Request"), body ?? typeof(void));
        request.Options.Set(new HttpRequestOptionsKey<Type>("Sindri.Response"), typeof(T));
    }
}
