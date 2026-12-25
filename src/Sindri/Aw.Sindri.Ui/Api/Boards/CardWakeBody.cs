namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>POST /sindri/agents/wake. The same request again gives the first answer again, so every field of a retry is the one sent first.</summary>
internal sealed record CardWakeBody(string RequestId, string Card, string Text, string Source, long ExpectSeat);
