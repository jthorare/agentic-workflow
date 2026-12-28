#pragma warning disable CS9113, CA1822, MA0041 // why: a stub until the tests go green

using Aw.Sindri.Ui.Phone.Chat;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>A chat's memory whose writes of typing wait, see <see cref="LateWrites"/>.</summary>
/// <param name="kept">Where the chat is kept.</param>
/// <param name="place">What names the chat on this phone.</param>
/// <param name="writes">The writes that wait.</param>
internal sealed class LateChatMemory(IChatMemory kept, string place, LateWrites writes) : IChatMemory
{
    /// <inheritdoc />
    public KeptChat? Load() => throw new NotSupportedException();

    /// <inheritdoc />
    public void Save(KeptChat chat) => throw new NotSupportedException();

    /// <inheritdoc />
    public void SaveSoon(KeptChat chat) => throw new NotSupportedException();

    /// <inheritdoc />
    public void Flush() => throw new NotSupportedException();
}
