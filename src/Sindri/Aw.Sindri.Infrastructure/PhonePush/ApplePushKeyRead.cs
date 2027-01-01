namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>What reading the key folder found: a key, a problem, or neither when there is no key file.</summary>
/// <param name="Key">The key that can sign.</param>
/// <param name="Problem">Why the key can't be used; it never holds anything from the files.</param>
/// <param name="Fix">What to do about it.</param>
internal sealed record ApplePushKeyRead(ApplePushKey? Key, string? Problem = null, string? Fix = null);
