using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>A chat's memory whose writes of typing wait, see <see cref="LateWrites"/>.</summary>
/// <param name="kept">Where the chat is kept.</param>
/// <param name="place">What names the chat on this phone.</param>
/// <param name="writes">The writes that wait.</param>
internal sealed class LateChatMemory(IChatMemory kept, string place, LateWrites writes) : IChatMemory
{
    /// <inheritdoc />
    public KeptChat? Load()
    {
        // why: another page of this chat may still have a write waiting
        writes.Flush();
        return kept.Load();
    }

    /// <inheritdoc />
    public void Save(KeptChat chat) => writes.Now(place, () => kept.Save(chat));

    /// <inheritdoc />
    public void SaveSoon(KeptChat chat) => writes.Later(place, () => kept.Save(chat));

    /// <inheritdoc />
    public void Flush() => writes.Flush();
}
