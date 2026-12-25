namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>POST /sindri/reviews/repos's body: the repo whose pull requests Sindri should read.</summary>
/// <param name="Repo">owner/name.</param>
internal sealed record ReadPullsSend(string Repo);
