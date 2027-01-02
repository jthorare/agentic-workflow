using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where a secret pointer's value lives (context spec §4 "Secrets").</summary>
[JsonConverter(typeof(StrictEnumConverter<SecretScheme>))]
public enum SecretScheme
{
    /// <summary>An environment variable: 'env:NAME'.</summary>
    Env = 1,

    /// <summary>A file readable by its owner only (no group or other permission bits): 'file:/absolute/path'.</summary>
    File = 2,

    /// <summary>A keychain entry (macOS keychain generic password, libsecret on Linux; unsupported elsewhere): 'keychain:&lt;service&gt;/&lt;account&gt;'.</summary>
    Keychain = 3,

    /// <summary>A 1Password field read through the 'op' CLI: 'op:&lt;vault&gt;/&lt;item&gt;/&lt;field&gt;'.</summary>
    OnePassword = 4,
}
