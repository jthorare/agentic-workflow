namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The kept picture.</summary>
/// <param name="Path">Its full path on the computer Sindri runs on: what the agent reads.</param>
internal sealed record CardPictureKeptView(string Path = "");
