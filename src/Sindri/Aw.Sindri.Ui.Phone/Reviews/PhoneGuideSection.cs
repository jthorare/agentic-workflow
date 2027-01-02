namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>One part of what to read, the most important first.</summary>
/// <param name="Title">Its name.</param>
/// <param name="Summary">What is in it.</param>
/// <param name="Risks">Why it needs care, one line each, or null.</param>
/// <param name="Files">Its files.</param>
/// <param name="More">How many files are not named here, or null.</param>
/// <param name="IsFirst">Whether a review has to read it.</param>
internal sealed record PhoneGuideSection(string Title, string Summary, string? Risks, IReadOnlyList<PhoneGuideFile> Files, string? More, bool IsFirst);
