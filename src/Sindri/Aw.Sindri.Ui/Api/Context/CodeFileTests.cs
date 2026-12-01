namespace Aw.Sindri.Ui.Api.Context;

/// <summary>A file of the code lens' answer, as far as the Context page reads it: which test files cover it (#2974).</summary>
/// <param name="Path">The repo path.</param>
/// <param name="TestedBy">The paths of the test files that cover it, by any basis.</param>
internal sealed record CodeFileTests(string Path, IReadOnlyList<string> TestedBy);
