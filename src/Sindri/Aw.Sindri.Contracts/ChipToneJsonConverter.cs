namespace Aw.Sindri.Contracts;

/// <summary>Reads and writes a <see cref="ChipTone"/> as its wire word; a tone this build doesn't know (or a non-string) reads as neutral.</summary>
public sealed class ChipToneJsonConverter() : WordEnumJsonConverter<ChipTone>(
    [(ChipTone.Attn, "attn"), (ChipTone.Fail, "fail"), (ChipTone.Ok, "ok"), (ChipTone.Neutral, "neutral")],
    ChipTone.Neutral);
