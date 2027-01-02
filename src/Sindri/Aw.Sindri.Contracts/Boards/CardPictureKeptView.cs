namespace Aw.Sindri.Contracts.Boards;

/// <summary>The kept picture.</summary>
/// <param name="Path">Its full path on the computer Sindri runs on: what the agent reads.</param>
public sealed record CardPictureKeptView(string Path = "");
